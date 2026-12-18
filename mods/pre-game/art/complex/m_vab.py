"""Module vab: everything inside the 150 m glass egg except its shell (shells) and the tracks and platform (railway).

* Floor: polished concrete (FloorConcrete) with painted lanes, hazard lines along the platform path, keep-out boxes,
  bay numbers, tyre marks, oil and water stains, drains, cable pits, joints (VabDecals, blended, vab_textures.py).
* Gallery at deck level (z 8) on three sides of the parked platform, 0.3 m from it: grating on steel joists and
  columns, rails with gates toward the platform, hose reels and an energy chain, two stairs with a landing, fire hose
  cabinets on the columns; the design station beside the south stair (desk, three screens and a big one, drawing table,
  rocket model) where a kitten opens the vehicle editor.
* Work decks in pairs on the side walls at 24, 44, 64 and 84 m: arched steel brackets from the frame, the inner edge
  drawn back round the craft, telescoping access bridges, rails, lamps, tool cabinets, level plates readable from
  below. A mast on each side with a lift and a stair tower joins them to the floor, tied back to the frame.
* Under the crown a ring girder that follows the egg carries two bridge cranes (girders, end trucks, trolley, hoist,
  cab); one hook block with its lifting beam hangs low (`moves='crane-hook'`, pivot at the ropes' top: the game sways
  it), the other is parked high. The door leaves rest stacked on two beams over the ring by the opening.
* Shop floor: a core stage and an upper stage half built on cradles, an engine on a dolly, fairing halves on stands, a
  payload in a clean tent, the foreman's glass office, pallet racking, forklift, tug, scaffold, ladders, gas bottles,
  tool chests, crates, barrels, cones, extinguishers, safety board, work lamps.

Frame: u along the rail axis (8 degrees, toward the opening), v to its left (north), origin at the VAB centre, z site
height. Machines and rocket hardware are baked into VabMachines, the cranes and masts' machinery into VabCranes (bake.py);
steel structure tiles in GreySteel, WhiteSteel and Grating. Photographs: art/reference/complex/vab-and-vertical-
integration/, itl-railway/, arched-steel-mezzanine/."""
import math

import kit
import vab_kit as K
from kit import Module, layout as lay, L
from vab_kit import local, piece, decal, railing

M = Module('vab')
V = lay.VAB
B = lay.BUBBLES['vab']
AD = lay.BUBBLES['admin']
G = L['vab']['gallery']
F0, D = lay.FLOOR, lay.DECK
GI, GO, GW = G['inner'], G['outer'], G['west']
GW = min(GW, -13.1)                                  # the railway's platform reaches u -12.8 at rest: keep 0.3 m off it
U_EAST = 14.0                                        # east end of the side galleries
STAIR_U, STAIR_W = 4.0, 3.0
YAW = math.degrees(V.a)
RNG = M.rng
CRAFT_R = L['vab']['craftMaxWidth'] / 2
DECKS = (24.0, 44.0, 64.0, 84.0)
R_IN = 15.5                                          # inner edge of the work decks (round the craft's axis)
MAST_U, MAST_V, MAST_H = 15.0, 24.0, 1.5             # mast centre (u, |v|) and half width
TOWER = (16.6, 19.0)                                 # stair tower u range, east of the mast
FL_W, FL_RUN, LAND = 1.1, 3.5, 1.1                   # stair tower flights: width, run, landing depth
TV0 = MAST_V - 2.8                                   # stair tower v range: TV0 .. TV0 + run + 2 landings
RING_Z = 124.0                                       # top of the ring girder (crane rail)
RING_R = B.r_at(RING_Z) - 2.6
CRANES = ((-3.0, 19.0, 100.5), (9.0, -17.0, 119.5))  # bridge u, trolley v, hook block bottom z


def site(u, v, z):
    return V.site(u, v, z)


def cbox(u, v, z0, su, sv, sz, yaw=0.0):
    """Box collider centred over VAB point (u, v), from z0 up sz, turned yaw from the axis."""
    M.collider_box(site(u, v, z0 + sz / 2), (su, sv, sz), yaw=YAW + yaw)


def lcol(lo, hi):
    kit.lcollider(M, V, lo, hi)


def seg_beam(t, p0, p1, w, h, up=(0, 0, 1), maxlen=10.0):
    """A long bar in spliced lengths of at most maxlen (pieces stay small for culling), with splice plates."""
    n = max(1, math.ceil(math.dist(p0, p1) / maxlen))
    for i in range(n):
        a, b = lay.lerp(p0, p1, i / n), lay.lerp(p0, p1, (i + 1) / n)
        t.beam(a, b, w, h, up=up)


def column(t, x, y, z0, z1, w, maxlen=10.0):
    n = max(1, math.ceil((z1 - z0) / maxlen))
    for i in range(n):
        za, zb = z0 + (z1 - z0) * i / n, z0 + (z1 - z0) * (i + 1) / n
        t.box((x - w / 2, y - w / 2, za), (x + w / 2, y + w / 2, zb))


def hoop(t, x0, x1, r0, r1, a0, a1, n=12):
    """Annular sector about the local x axis from x0 to x1: angle 0 straight down, positive toward +y."""
    loops = []
    for i in range(n + 1):
        a = a0 + (a1 - a0) * i / n
        cy, cz = math.sin(a), -math.cos(a)
        loops.append([(x, r * cy, r * cz) for r, x in ((r0, x0), (r1, x0), (r1, x1), (r0, x1))])
    t.rings(loops)


def xtube(t, x0, x1, r, n=24, r1=None):
    t.cylinder((x0, 0, 0), (x1, 0, 0), r, n, r1=r1)


def xrevolve(t, loop, x=0.0, n=24):
    """Closed loop of (radius, x) points turned about the local x axis."""
    t.revolve(loop, (x, 0, 0), (1, 0, 0), n)


def inside_room(u, v, z, margin):
    """True where a point keeps `margin` inside the VAB's shell and outside Mission Control's."""
    p = site(u, v, z)
    return B.outside(p) < -margin and AD.outside(p) > margin


# =====================================================================================================================
# Floor
M.slab('Floor', lay.floor_outline('vab'), F0, .75, 'FloorConcrete')

# =====================================================================================================================
# Gallery at deck level: grating on joists, edge channels, columns with knee braces, rails with gates.
STRIPS = [((-GO, GI), (U_EAST, GO)), ((-GO, -GO), (U_EAST, -GI)), ((-GO, -GI), (GW, GI))]
COLS_U = (-16.5, -9.5, -2.5, 6.5, 13.5)
GATES = (-8.0, -2.0, 6.0)                             # gate openings (u) in the side galleries' inner rails
GATE_W = 2.2
with piece(M, 'Gallery', 'Grating', interior=True) as t:
    for (u0, v0), (u1, v1) in STRIPS:
        t.box((u0, v0, D - .05), (u1, v1, D))
for (u0, v0), (u1, v1) in STRIPS:
    lcol((u0, v0, D - .4), (u1, v1, D))

gallery_cols = []
with piece(M, 'GalleryFrame', 'GreySteel', interior=True) as t:
    for (u0, v0), (u1, v1) in STRIPS:
        # edge channels on all four sides, joists across every 1.5 m
        for a, b in (((u0, v0), (u1, v0)), ((u0, v1), (u1, v1)), ((u0, v0), (u0, v1)), ((u1, v0), (u1, v1))):
            seg_beam(t, (a[0], a[1], D - .3), (b[0], b[1], D - .3), .16, .45)
        if v1 - v0 < 10:                                         # side strips: joists across v
            n = int((u1 - u0) / 1.5)
            for i in range(1, n):
                u = u0 + (u1 - u0) * i / n
                t.box((u - .05, v0 + .08, D - .35), (u + .05, v1 - .08, D - .05))
        else:
            n = int((v1 - v0) / 1.5)
            for i in range(1, n):
                v = v0 + (v1 - v0) * i / n
                t.box((u0 + .08, v - .05, D - .35), (u1 - .08, v + .05, D - .05))
    for sg in (-1, 1):
        for u in COLS_U:
            for v in (GI + .5, GO - .4):
                gallery_cols.append((u, sg * v))
    gallery_cols += [(-16.5, 0.0), (GW - .4, 0.0)]
    for u, v in gallery_cols:
        column(t, u, v, F0, D - .5, .3)
        t.box((u - .3, v - .3, F0), (u + .3, v + .3, F0 + .03))                # base plate
        t.box((u - .22, v - .22, D - .55), (u + .22, v + .22, D - .5))          # cap plate
    # knee braces under the edge channels along u, and X bracing in the outer bays
    for sg in (-1, 1):
        v = sg * (GO - .4)
        for u in COLS_U:
            for du in (-1, 1):
                if -GO < u + du * 1.6 < U_EAST:
                    t.beam((u, v, D - 2.0), (u + du * 1.6, v, D - .5), .12, .12)
        for ua, ub in zip(COLS_U, COLS_U[1:]):
            if ub - ua > 8:
                continue
            t.beam((ua, v, F0 + .3), (ub, v, D - .7), .1, .1, up=(0, 1, 0))
            t.beam((ua, v, D - .7), (ub, v, F0 + .3), .1, .1, up=(0, 1, 0))
    # columns of the west strip carry a cross beam under it
    for u in (-16.5, GW - .4):
        seg_beam(t, (u, -GI, D - .55), (u, GI, D - .55), .25, .5)

# Rails: outer edges (open where the stairs arrive), east ends, the inner edges with gates toward the platform.
S0, S1 = STAIR_U - STAIR_W / 2 - .1, STAIR_U + STAIR_W / 2 + .1


def gated(u0, u1, gates):
    """Runs of u from u0 to u1 with gaps of GATE_W at the gates."""
    runs, a = [], u0
    for g in sorted(gates):
        runs.append((a, g - GATE_W / 2))
        a = g + GATE_W / 2
    runs.append((a, u1))
    return runs


with piece(M, 'GalleryRails', 'VabMachines', default='YellowPaint', interior=True) as t:
    for sg in (-1, 1):
        vo, vi = sg * (GO - .05), sg * (GI + .06)
        for u0, u1 in ((-GO + .05, S0), (S1, U_EAST - .05)):
            railing(t, [(u0, vo, D), (u1, vo, D)])
            lo, hi = sorted((sg * (GO - .15), sg * (GO + .05)))
            lcol((u0, lo, D), (u1, hi, D + 1.0))
        railing(t, [(U_EAST - .05, sg * GI, D), (U_EAST - .05, sg * GO, D)])
        lo, hi = sorted((sg * GI, sg * GO))
        lcol((U_EAST - .15, lo, D), (U_EAST + .05, hi, D + 1.0))
        for u0, u1 in gated(-GO + .3, U_EAST - .1, GATES):
            railing(t, [(u0, vi, D), (u1, vi, D)])
            lo, hi = sorted((sg * (GI + .01), sg * (GI + .16)))
            lcol((u0, lo, D), (u1, hi, D + 1.0))
        # gates: a leaf swung back along the rail, a spring hinge post, a latch post
        for g in GATES:
            a = g - GATE_W / 2
            t.box((a - .06, vi - .06, D), (a + .06, vi + .06, D + 1.1))
            t.box((g + GATE_W / 2 - .06, vi - .06, D), (g + GATE_W / 2 + .06, vi + .06, D + 1.1))
            w = sg * .12
            for z in (.15, .55, .95):
                t.box((a - GATE_W + .25, vi + w - .02, D + z), (a - .05, vi + w + .02, D + z + .05))
            for x in (a - GATE_W + .25, a - .05):
                t.box((x - .02, vi + w - .02, D + .15), (x + .02, vi + w + .02, D + 1.0))
    # west edge: outer rail only; the platform's own rail closes its end
    railing(t, [(-GO + .05, -GO, D), (-GO + .05, GO, D)])
    lcol((-GO - .05, -GO, D), (-GO + .15, GO, D + 1.0))

# Toe plates of the inner edge painted with hazard bands; the stair noses in yellow.
with piece(M, 'GalleryEdge', 'HazardStripe', interior=True, shadow=False) as t:
    for sg in (-1, 1):
        for u0, u1 in ((-GO, U_EAST),):
            lo, hi = sorted((sg * GI, sg * (GI + .02)))
            t.box((u0, lo, D - .3), (u1, hi, D + .02))
    t.box((GW - .02, -GI, D - .3), (GW, GI, D + .02))

# =====================================================================================================================
# Stairs from the floor to the gallery's outer edges, with a landing half way: open steel treads on two stringers.
rise = D - F0
run = rise / 2 / math.tan(math.radians(30))
STAIR_FOOT = GO + 2 * run + 2.0                      # |v| at the foot of each stair
with piece(M, 'Stairs', 'GreySteel', interior=True) as t, piece(M, 'StairTreads', 'Grating', interior=True) as g:
    for sg in (-1, 1):
        path = [(STAIR_U, sg * STAIR_FOOT, F0), (STAIR_U, sg * (GO + run + 2.0), F0 + rise / 2),
                (STAIR_U, sg * (GO + run), F0 + rise / 2), (STAIR_U, sg * GO, D)]   # flush with the gallery edge
        sp = [site(*p) for p in path]
        for a, b in zip(sp, sp[1:]):
            M.ramp(a, b, STAIR_W)
        for (ua, va, za), (ub, vb, zb) in zip(path, path[1:]):
            if abs(zb - za) < .01:                                   # landing
                lo, hi = sorted((va, vb))
                g.box((ua - STAIR_W / 2, lo, za - .05), (ua + STAIR_W / 2, hi, za))
                for w in (-1, 1):
                    t.box((ua + w * STAIR_W / 2 - .08, lo, za - .3), (ua + w * STAIR_W / 2 + .08, hi, za))
                    railing(t, [(ua + w * (STAIR_W / 2 - .05), va, za), (ua + w * (STAIR_W / 2 - .05), vb, za)], toe=False)
                for w in (-1, 1):                                    # landing posts to the floor
                    for vv in (lo + .2, hi - .2):
                        column(t, ua + w * (STAIR_W / 2 - .15), vv, F0, za - .3, .2)
                continue
            n = max(1, round(abs(zb - za) / kit.STEP_RISE))
            for i in range(n):
                f0, f1 = i / n, (i + 1) / n
                vv0, vv1 = va + (vb - va) * f0, va + (vb - va) * f1
                z = za + (zb - za) * f1 if zb > za else za + (zb - za) * f0
                lo, hi = sorted((vv0, vv1))
                g.box((ua - STAIR_W / 2 + .12, lo, z - .04), (ua + STAIR_W / 2 - .12, hi, z))
            for w in (-1, 1):                                        # stringers
                x = ua + w * (STAIR_W / 2 - .05)
                t.beam((x, va, za - .15), (x, vb, zb - .15), .1, .35, up=(0, 0, 1))
                railing(t, [(x, va, za), (x, vb, zb)], toe=False, post=1.6)
    # Lay the grating in the VAB frame before the gallery stairs turn with the building.
    kit.project_tiles(g.bm, 'Grating', local=True)

# =====================================================================================================================
# Design station beside the south stair: a long desk, three screens on arms and a big one behind on a frame, a drawing
# table, a rocket model on its plinth, a sign. Here a kitten opens the vehicle editor.
DS = (STAIR_U + 4.5, -(GO + 2 * run - 1.0))
du, dv = DS
DESK_Z = F0 + .5
with piece(M, 'Station', 'Props', interior=True, cell='PaintedGreyMetal') as t:
    with t.cell('Oak'):
        t.box((du - .5, dv - 1.4, DESK_Z - .04), (du + .5, dv + 1.4, DESK_Z))                # desk top
        t.box((du - .5, dv + 1.4, DESK_Z - .04), (du + .3, dv + 2.6, DESK_Z))                # return toward the stair
    for v in (dv - 1.35, dv + 1.3, dv + 2.5):
        for u in (du - .45, du + .45):
            if v > dv + 2 and u > du + .2:
                continue
            t.box((u - .03, v - .03, F0), (u + .03, v + .03, DESK_Z - .04))
    t.box((du - .48, dv - 1.38, F0 + .08), (du - .44, dv + 1.38, DESK_Z - .1))              # modesty panel
    with t.cell('BlackPlastic'):
        t.box((du - .25, dv + 1.6, F0), (du + .2, dv + 2.0, F0 + .42))                     # computer under the desk
    # monitor arms on a post
    t.box((du - .45, dv - .03, DESK_Z), (du - .39, dv + .03, DESK_Z + .55))
    t.box((du - .45, dv - 1.0, DESK_Z + .48), (du - .39, dv + 1.0, DESK_Z + .52))
    # drawing table: tilted board on an A frame
    tu, tv = du + 2.2, dv - 2.2
    for v in (tv - .5, tv + .5):
        t.beam((tu - .45, v, F0), (tu - .1, v, F0 + .75), .04, .04)
        t.beam((tu + .45, v, F0), (tu - .1, v, F0 + .75), .04, .04)
    with t.cell('Whiteboard'):
        t.obox((tu, tv, F0 + .7), (math.cos(math.radians(30)) * .45, 0, math.sin(math.radians(30)) * .45),
               (0, .6, 0), (-math.sin(math.radians(30)) * .015, 0, math.cos(math.radians(30)) * .015))
    with t.cell('PrintedPaper'):
        t.obox((tu - .02, tv + .05, F0 + .72), (math.cos(math.radians(30)) * .32, 0, math.sin(math.radians(30)) * .32),
               (0, .42, 0), (-math.sin(math.radians(30)) * .02, 0, math.cos(math.radians(30)) * .02))
    # plan chest beside it
    with t.cell('PaintedWhiteMetal'):
        t.box((tu - .4, tv + .9, F0), (tu + .4, tv + 1.9, F0 + .55))
    # rocket model plinth
    t.box((du + 1.4, dv + 1.8, F0), (du + 1.9, dv + 2.3, F0 + .6))
with piece(M, 'StationScreens', 'Screens', interior=True) as t:
    for k, (v, cell) in enumerate(((dv - .62, 'Trajectory'), (dv, 'VabCamera'), (dv + .62, 'CadRover'))):
        a = math.radians((k - 1) * -12)
        cu, cv = du - .36, v
        ex = (-math.sin(a) * .29, math.cos(a) * .29, 0)
        nrm = (math.cos(a) * .015, math.sin(a) * .015, 0)
        with t.cell(cell):
            t.obox((cu, cv, DESK_Z + .55), ex, (0, 0, .18), nrm)
    # big screen behind the desk on a frame
    with t.cell('LaunchTelemetry'):
        t.box((du - .95, dv - 1.25, F0 + 1.3), (du - .9, dv + 1.25, F0 + 2.75))
with piece(M, 'StationFrame', 'GreySteel', interior=True) as t:
    for v in (dv - 1.3, dv + 1.3):
        t.box((du - 1.02, v - .05, F0), (du - .96, v + .05, F0 + 2.85))
        t.box((du - 1.2, v - .25, F0), (du - .8, v + .25, F0 + .03))
    t.box((du - 1.02, dv - 1.3, F0 + 2.8), (du - .96, dv + 1.3, F0 + 2.86))
    # sign post
    for v in (dv - .9, dv + .9):
        t.box((du - 1.0, v - .03, F0 + 2.86), (du - .98, v + .03, F0 + 3.2))
with piece(M, 'StationSign', 'Signs', interior=True) as t:
    with t.cell('DesignStation'):
        t.box((du - 1.01, dv - 1.0, F0 + 3.2), (du - .97, dv + 1.0, F0 + 3.7))
M.interactable('design-station', 'box', site(du, dv, F0 + .8), (1.4, 2.8, 1.6), YAW)
M.place('Chair', site(du + .95, dv - .3, F0), YAW + 175)
M.place('Keyboard', site(du + .05, dv - .1, DESK_Z), YAW + 180)
M.place('Mouse', site(du + .05, dv + .35, DESK_Z), YAW + 180)
M.place('Lamp', site(du - .2, dv + 1.15, DESK_Z), YAW + 200)
M.place('Mug', site(du + .15, dv - .9, DESK_Z), YAW + 40)
M.desk(site(du - .1, dv + 2.0, DESK_Z), YAW)
cbox(du, dv + .6, F0, 1.0, 4.0, DESK_Z - F0)
cbox(du - .95, dv, F0, .2, 2.7, 3.3)
cbox(du + 2.2, dv - 2.2, F0, 1.0, 1.2, .9)
cbox(du + 2.2, dv - .8, F0, .8, 1.0, .55)
cbox(du + 1.65, dv + 2.05, F0, .5, .5, 1.3)
# the rocket model: a three stage white rocket with black roll bands, 0.7 m tall, on the plinth
with piece(M, 'RocketModel', 'VabMachines', default='WhitePaint', interior=True) as t:
    with local(t, du + 1.65, dv + 2.05, F0 + .6) as r:
        prof = [(0, 0), (.06, 0), (.06, .02), (.055, .3), (.045, .32), (.045, .52), (.04, .6), (.022, .68), (0, .74)]
        r.lathe(prof, (0, 0, 0), (0, 0, 1), 12)
        with r.surface('BlackPaint'):
            r.cylinder((0, 0, .12), (0, 0, .15), .058, 12)
            r.cylinder((0, 0, .4), (0, 0, .43), .047, 12)
            for k in range(4):
                a = k * math.pi / 2
                r.hull([(math.cos(a) * x, math.sin(a) * x + y, z) for x in (.05, .1) for z in (.0, .08 if x > .08 else .14)
                        for y in (-.004, .004)])
        with r.surface('Brass'):
            r.cylinder((0, 0, -.02), (0, 0, .0), .09, 12)

# =====================================================================================================================
# Work decks: pairs on the side walls, inner edge an arc round the craft (R_IN), outer edge 2.6 m inside the shell
# (and Mission Control's), carried on arched brackets that spring from the frame below.
V_EAST = CRAFT_R + .6                                # east of the axis the craft rolls out: decks keep behind this


def inner_v(u):
    """|v| of a deck's inner edge: an arc round the craft's axis, straight where the craft's path to the opening runs."""
    return max(math.sqrt(R_IN ** 2 - u * u), V_EAST) if u > 0 else math.sqrt(R_IN ** 2 - u * u)


def deck_outline(z, sg):
    """Plan outline (u, v) of a deck from u -10 to 10 on side sg: the inner arc, then the outer limit, back."""
    us = [-10.0 + 20.0 * i / 16 for i in range(17)]
    inner = [(u, sg * inner_v(u)) for u in us]
    outer = []
    for u in us:
        lo, hi = inner_v(u), 45.0
        for _ in range(40):
            mid = (lo + hi) / 2
            if inside_room(u, sg * mid, z, 2.6) and inside_room(u, sg * mid, z - .6, 2.6):
                lo = mid
            else:
                hi = mid
        outer.append((u, sg * lo))
    pts = inner + outer[::-1]
    if sg < 0:
        pts = pts[::-1]
    return pts, inner, outer


DECK_INFO = {}
for z in DECKS:
    for sg in (-1, 1):
        pts, inner, outer = deck_outline(z, sg)
        DECK_INFO[(z, sg)] = (inner, outer)
        with piece(M, f'WorkDeck{int(z)}{"N" if sg > 0 else "S"}', 'Grating', interior=True) as t:
            t.prism_z(pts, z - .06, z)
        with piece(M, f'DeckFrame{int(z)}{"N" if sg > 0 else "S"}', 'GreySteel', interior=True) as t:
            # fascia round the inner arc and the ends, edge beam on the outer edge, joists radially
            for a, b in zip(inner, inner[1:]):
                t.beam((a[0], a[1], z - .45), (b[0], b[1], z - .45), .14, .8)
            for a, b in zip(outer, outer[1:]):
                t.beam((a[0], a[1], z - .4), (b[0], b[1], z - .4), .14, .7)
            for k in (0, -1):
                t.beam((inner[k][0], inner[k][1], z - .45), (outer[k][0], outer[k][1], z - .45), .14, .8)
            for k in range(2, 16, 2):
                t.beam((inner[k][0], inner[k][1], z - .35), (outer[k][0], outer[k][1], z - .35), .1, .5)
            # arched brackets: from the frame 9 m below up and in, under the inner edge
            for k in (1, 8, 15):
                ui, vi = inner[k]
                uo, vo = outer[k]
                ro = math.hypot(uo, vo)
                zb = z - 9.0
                rw = B.r_at(zb) - 1.25                                 # the structure's inner face there
                ang = math.atan2(vi, ui)
                rin = math.hypot(ui, vi) + .5
                path = []
                for i in range(13):
                    f = i / 12
                    th = f * math.pi / 2
                    r_ = rw - (rw - rin) * math.sin(th)
                    zz = zb + (z - .8 - zb) * (1 - math.cos(th)) ** .85
                    path.append((r_ * math.cos(ang), r_ * math.sin(ang), zz))
                prof = [(-.18, -.35), (.18, -.35), (.18, .35), (-.18, .35)]
                t.sweep(path, prof, [(0, 0, 1)] * 13)
                # tie from the deck's outer edge back to the frame, and the shoe on the frame
                rt = B.r_at(z - .4) - 1.2
                t.beam((ro * math.cos(ang), ro * math.sin(ang), z - .4), (rt * math.cos(ang), rt * math.sin(ang), z - .4), .3, .5)
                t.box((rw * math.cos(ang) - .4, rw * math.sin(ang) - .4, zb - .5), (rw * math.cos(ang) + .4, rw * math.sin(ang) + .4, zb + .5))
            # a ledger along the frame joins the brackets' shoes: the decks read as hung from the egg's structure
            zb = z - 9.0
            rw = B.r_at(zb) - 1.25
            a0 = math.atan2(inner[1][1], inner[1][0])
            a1 = math.atan2(inner[15][1], inner[15][0])
            n = max(2, int(abs(a1 - a0) * rw / 4.0))
            pts_ = [(rw * math.cos(a0 + (a1 - a0) * i / n), rw * math.sin(a0 + (a1 - a0) * i / n)) for i in range(n + 1)]
            for (xa, ya), (xb, yb) in zip(pts_, pts_[1:]):
                t.beam((xa, ya, zb), (xb, yb, zb), .3, .6)
        with piece(M, f'DeckRails{int(z)}{"N" if sg > 0 else "S"}', 'VabMachines', default='YellowPaint', interior=True) as t:
            railing(t, [(u, v, z) for u, v in inner], post=1.8)
            railing(t, [(inner[0][0] - .02, inner[0][1], z), (outer[0][0] - .02, outer[0][1], z)])
            # the east end opens to the mast's landing
            railing(t, [(inner[-1][0] + .02, inner[-1][1], z), (inner[-1][0] + .02, sg * (MAST_V - 3.0), z)])
        # colliders: the deck in convex slices, its rails
        for k in range(0, 16, 2):
            poly = [inner[k], inner[k + 2], outer[k + 2], outer[k]]
            M.collider_hull([site(u, v, zz) for u, v in poly for zz in (z - .4, z)])
            a, b = inner[k], inner[k + 2]
            c = site((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, z + .5)
            ang = math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))
            M.collider_box(c, (math.dist(a, b), .15, 1.0), yaw=YAW + ang)
        lo, hi = sorted((inner[0][1], outer[0][1]))
        lcol((inner[0][0] - .15, lo, z), (inner[0][0], hi, z + 1.0))

# Telescoping access bridges: from the middle of each deck's inner edge toward the craft, in two nested boxes, held
# 0.6 m outside the craft's room.
with piece(M, 'DeckBridges', 'VabMachines', default='GreyPaint', interior=True) as t:
    for z in DECKS:
        for sg in (-1, 1):
            r1 = CRAFT_R + .6
            mid = (R_IN + r1) / 2 + .6
            lo, hi = sorted((sg * mid, sg * (R_IN + .3)))
            t.box((-.9, lo, z - .5), (.9, hi, z))                              # outer sleeve, under the deck's edge
            lo, hi = sorted((sg * r1, sg * (mid + .4)))
            with t.surface('TreadPlate'):
                t.box((-.75, lo, z - .35), (.75, hi, z - .03))                 # inner sleeve, run out
            tip = sg * r1
            with t.surface('HazardPaint'):
                t.box((-.76, min(tip, tip + sg * .15), z - .36), (.76, max(tip, tip + sg * .15), z - .02))
            for w in (-1, 1):
                railing(t, [(w * .8, sg * (r1 + .1), z - .03), (w * .8, sg * (R_IN + .3), z)], toe=False, post=1.4)
            lo, hi = sorted((sg * r1, sg * R_IN))
            lcol((-.75, lo, z - .4), (.75, hi, z - .03))

# Deck lamps and tool cabinets (Props atlas), level plates on the fascias (decals below).
with piece(M, 'DeckKit', 'Props', interior=True, cell='PaintedGreyMetal') as t:
    for z in DECKS:
        for sg in (-1, 1):
            inner, outer = DECK_INFO[(z, sg)]
            # lamp heads under the deck's fascia, every few metres, and on rail posts facing the craft
            for k in (2, 6, 10, 14):
                u, v = inner[k]
                with t.cell('BlackPlastic'):
                    t.box((u - .35, v + sg * .3 - .2, z - 1.05), (u + .35, v + sg * .3 + .2, z - .85))
                with t.cell('LampGlow'):
                    t.box((u - .3, v + sg * .3 - .16, z - 1.08), (u + .3, v + sg * .3 + .16, z - 1.05))
            # tool cabinets against the outer edge
            for k, cellname in ((4, 'PaintedBlueMetal'), (11, 'SafetyRed')):
                u, v = outer[k]
                v -= sg * .6
                with t.cell(cellname):
                    t.box((u - .45, v - .25, z), (u + .45, v + .25, z + 1.1))
                lo, hi = sorted((v - sg * .25, v - sg * .27))
                with t.cell('Labels'):
                    t.box((u - .3, lo, z + .8), (u + .3, hi, z + 1.0))
                cbox(u, v, z, .9, .5, 1.1)

# =====================================================================================================================
# Masts: a lattice mast on each side with a lift, and a stair tower beside it, tied back to the frame; landings and
# bridges join them to every deck.
MAST_TOP = DECKS[-1] + 4.0
LEVELS = (F0,) + DECKS


def lift_frame(t, mu, mv, bottom, top):
    """Lattice on three sides, lift guides on the open west side. Braces alternate every 4 m."""
    h = MAST_H
    corners = [(mu + a * h, mv + b * h) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    for x, y in corners:
        t.box((x - .16, y - .16, bottom), (x + .16, y + .16, top))
    for y in (mv - .6, mv + .6):
        t.box((mu - h - .17, y - .05, bottom), (mu - h - .07, y + .05, top))
    for k in range(math.ceil((top - bottom) / 4)):
        z = bottom + 4 * k
        for i, ((ax, ay), (bx, by)) in enumerate(zip(corners, corners[1:] + corners[:1])):
            t.beam((ax, ay, z), (bx, by, z), .16, .2)
            if i < 3 and z + 4 <= top:
                if (k + i) % 2:
                    t.beam((ax, ay, z), (bx, by, z + 4), .1, .1)
                else:
                    t.beam((bx, by, z), (ax, ay, z + 4), .1, .1)


def flights():
    """Lane 0 climbs away from the gallery (+|v|), lane 1 back. Every deck ends on the near landing."""
    for za, zb in zip(LEVELS, LEVELS[1:]):
        n = 2 * max(1, round((zb - za) / 4.0))
        h = (zb - za) / n
        for i in range(n):
            yield za, za + i * h, za + (i + 1) * h, i % 2


LANE_U = ((TOWER[0], TOWER[0] + FL_W), (TOWER[1] - FL_W, TOWER[1]))
NEAR = (TV0, TV0 + LAND)
FAR = (TV0 + LAND + FL_RUN, TV0 + 2 * LAND + FL_RUN)


def stair_flight(steel, tread, lane, va, vb, lo, hi, z0, z1):
    """A grating ramp on two stringers, its handrail and the landing at its top."""
    ua, ub = LANE_U[lane]
    tread.hull([(x, y, z + dz) for x in (ua, ub) for y, z in ((va, z0), (vb, z1)) for dz in (0, -.06)])
    for x in (ua - .04, ub + .04):
        steel.beam((x, va, z0 - .12), (x, vb, z1 - .12), .08, .25)
    xo = ua - .03 if lane == 0 else ub + .03
    steel.beam((xo, va, z0 + 1.0), (xo, vb, z1 + 1.0), .05, .05)
    steel.box((xo - .025, (va + vb) / 2 - .025, (z0 + z1) / 2), (xo + .025, (va + vb) / 2 + .025, (z0 + z1) / 2 + 1.0))
    tread.box((TOWER[0], lo, z1 - .06), (TOWER[1], hi, z1))
    steel.box((TOWER[0], lo, z1 - .26), (TOWER[1], lo + .1, z1 - .06))


LIFT_SPAN = 16      # four bays, so the next instance starts on the same diagonal
with M.prop('VabLiftFrame', 'GreySteel', structure='interior') as t:
    lift_frame(t, 0, 0, 0, LIFT_SPAN)

with piece(M, 'Masts', 'GreySteel', interior=True) as t, piece(M, 'MastTreads', 'Grating', interior=True) as g:
    for sg in (-1, 1):
        mu, mv = MAST_U, sg * MAST_V
        h = MAST_H
        base = F0
        while base + LIFT_SPAN <= MAST_TOP:
            M.place('VabLiftFrame', site(mu, mv, base), YAW)
            base += LIFT_SPAN
        lift_frame(t, mu, mv, base, MAST_TOP)
        # Counterweight inside, machine room on top.
        t.box((mu - .4, mv - .5, 60.0), (mu + .4, mv + .5, 63.0))
        t.box((mu - h - .2, mv - h - .2, MAST_TOP), (mu + h + .2, mv + h + .2, MAST_TOP + .2))
        # ties back to the frame: radial beams with a knee brace each
        ang = math.atan2(mv, mu)
        for z in (22.0, 42.0, 62.0, 82.0):
            r0 = math.hypot(mu, mv) + h
            r1 = B.r_at(z) - 1.2
            p0 = (r0 * math.cos(ang), r0 * math.sin(ang), z)
            p1 = (r1 * math.cos(ang), r1 * math.sin(ang), z)
            seg_beam(t, p0, p1, .3, .45)
            t.beam((r0 * math.cos(ang), r0 * math.sin(ang), z - 3.0), ((r0 + 2.5) * math.cos(ang), (r0 + 2.5) * math.sin(ang), z - .2), .18, .18)
            t.box((p1[0] - .5, p1[1] - .5, z - .7), (p1[0] + .5, p1[1] + .5, z + .7))
        t.box((mu - h - .4, mv - h - .4, F0), (mu + h + .4, mv + h + .4, F0 + .05))
        cbox(mu, mv, F0, 2 * h + .3, 2 * h + .3, MAST_TOP - F0)
        # stair tower: corner posts, a frame at each landing, flights as grating ramps on channel stringers
        tv = sorted((sg * NEAR[0], sg * FAR[1]))
        tcorners = [(u, v) for u in TOWER for v in tv]
        for x, y in tcorners:
            column(t, x, y, F0, LEVELS[-1] + 1.2, .14, 12.0)
        # Above the taller first storey the same ten flights repeat. Each side has its own
        # handedness. The local origin is the VAB axis at the bottom of the storey.
        suffix = 'N' if sg > 0 else 'S'
        frame, grate = 'VabStairFrame' + suffix, 'VabStairGrate' + suffix
        for za, zb in zip(DECKS, DECKS[1:]):
            assert zb - za == DECKS[1] - DECKS[0]
            for name in (frame, grate):
                M.place(name, site(0, 0, za), YAW)
        for za, z0, z1, lane in flights():
            ua, ub = LANE_U[lane]
            va, vb = (NEAR[1], FAR[0]) if lane == 0 else (FAR[0], NEAR[1])
            va, vb = sg * va, sg * vb
            end = FAR if lane == 0 else NEAR
            lo, hi = sorted((sg * end[0], sg * end[1]))
            M.ramp(site((ua + ub) / 2, va, z0), site((ua + ub) / 2, vb, z1), FL_W)
            lcol((TOWER[0], lo, z1 - .3), (TOWER[1], hi, z1))
            if za == F0:
                stair_flight(t, g, lane, va, vb, lo, hi, z0, z1)
            elif za == DECKS[0]:
                with M.prop(frame, 'GreySteel', structure='interior') as steel, M.prop(grate, 'Grating', structure='interior') as tread:
                    stair_flight(steel, tread, lane, va, vb, lo, hi, z0 - za, z1 - za)
        # walls of the tower for walking: the east side, the far end, the mast side and between the lanes
        zt = LEVELS[-1] + 1.2
        lo, hi = sorted((sg * NEAR[0], sg * FAR[1]))
        lcol((TOWER[1], lo, F0), (TOWER[1] + .1, hi, zt))
        far = sg * FAR[1]
        lcol((TOWER[0], min(far, far + sg * .1), F0), (TOWER[1], max(far, far + sg * .1), zt))
        lo2, hi2 = sorted((sg * NEAR[1], sg * FAR[1]))
        lcol((TOWER[0] - .1, lo2, F0), (TOWER[0], hi2, zt))
        lo3, hi3 = sorted((sg * NEAR[1], sg * FAR[0]))
        lcol((LANE_U[0][1] + .02, lo3, F0), (LANE_U[1][0] - .02, hi3, zt))
        # cladding mesh on the tower's outer side, in strips
        for z in range(int(F0), int(zt) - 4, 4):
            t.box((TOWER[1] + .05, tv[0], z + 1.0), (TOWER[1] + .07, tv[1], z + 1.1))
        # landings and bridges to the decks at every level: near landing west to the deck's end and the lift's door
        for z in DECKS:
            lo, hi = sorted((sg * NEAR[0], sg * NEAR[1]))
            g.box((10.0, lo, z - .06), (TOWER[0], hi, z))
            lo2, hi2 = sorted((sg * NEAR[1], sg * (MAST_V + h)))
            g.box((10.0, lo2, z - .06), (mu - h - .3, hi2, z))
            t.beam((10.0, sg * NEAR[0], z - .2), (TOWER[0], sg * NEAR[0], z - .2), .14, .3)
            t.beam((10.0, sg * (MAST_V + h), z - .2), (mu - h - .3, sg * (MAST_V + h), z - .2), .14, .3)
            railing(t, [(10.2, sg * (NEAR[0] + .05), z), (TOWER[0], sg * (NEAR[0] + .05), z)], toe=True)
            railing(t, [(10.2, sg * (MAST_V + h - .05), z), (mu - h - .3, sg * (MAST_V + h - .05), z)], toe=True)
            lcol((10.0, lo, z - .3), (TOWER[0], hi, z))
            lcol((10.0, lo2, z - .3), (mu - h - .3, hi2, z))
            lo, hi = sorted((sg * (NEAR[0] - .1), sg * NEAR[0]))
            lcol((10.0, lo, z), (TOWER[0], hi, z + 1.0))

# Lift cars and their landing gates, and the lift machine (VabCranes).
with piece(M, 'MastMachines', 'VabCranes', default='YellowPaint', interior=True) as t:
    for sg in (-1, 1):
        mu, mv = MAST_U, sg * MAST_V
        x0 = mu - MAST_H - .25
        with local(t, x0, mv, F0, 180) as c:                  # the car faces west, x out of its door
            c.box((0.0, -.8, 0.0), (1.5, .8, .15))
            with c.surface('Perforated'):
                c.box((0.0, -.8, .15), (1.5, -.76, 2.2))
                c.box((0.0, .76, .15), (1.5, .8, 2.2))
                c.box((1.46, -.76, .15), (1.5, .76, 2.2))
            with c.surface('Galvanised'):
                for x in (.05, .25, .45, .65):
                    c.box((x, -.75, .15), (x + .08, .75, 2.1))               # the folding gate, half open
            c.box((0.0, -.8, 2.2), (1.5, .8, 2.45))
            with c.surface('GreyPaint'):
                c.box((.3, -.5, 2.45), (1.2, .5, 2.9))                       # drive on the roof
            with c.surface('WarningLight'):
                c.cylinder((.4, .6, 2.45), (.4, .6, 2.6), .07, 8)
            with c.surface('StencilYellow'):
                c.box((1.5, -.5, .9), (1.52, .5, 1.5))
        cbox(x0 - .75, mv, F0, 1.5, 1.6, 2.9)
        for z in DECKS:
            with local(t, mu - MAST_H - 1.0, mv, z, 180) as c:
                with c.surface('Galvanised'):
                    for y in (-.8, .8):
                        c.box((-.05, y - .04, 0), (.05, y + .04, 2.1))
                    c.box((-.05, -.8, 2.05), (.05, .8, 2.15))
        t.box((mu - .9, mv - .9, MAST_TOP + .2), (mu + .9, mv + .9, MAST_TOP + 1.6))

# =====================================================================================================================
# The ring girder under the crown: a box girder that follows the egg, on brackets from the frame, with its crane rail.
with piece(M, 'RingGirder', 'GreySteel', interior=True) as t:
    for q in range(8):
        a0 = V.a * 0 + q * math.pi / 4 + .002
        a1 = a0 + math.pi / 4 - .004
        t.ring((0, 0), RING_R - .7, RING_R + .7, RING_Z - 1.8, RING_Z - .15, a0, a1, 6)
        t.ring((0, 0), RING_R - .12, RING_R + .12, RING_Z - .15, RING_Z, a0, a1, 6)
    for k in range(24):
        a = k * math.tau / 24 + math.pi / 24
        r1 = B.r_at(RING_Z - 1.0) - 1.15
        p0 = ((RING_R + .7) * math.cos(a), (RING_R + .7) * math.sin(a), RING_Z - 1.0)
        p1 = (r1 * math.cos(a), r1 * math.sin(a), RING_Z - 1.0)
        t.beam(p0, p1, .4, .8)
        rb = B.r_at(RING_Z - 6.0) - 1.2
        t.beam(((RING_R - .2) * math.cos(a), (RING_R - .2) * math.sin(a), RING_Z - 1.8),
               (rb * math.cos(a), rb * math.sin(a), RING_Z - 6.0), .25, .25)
        t.box((rb * math.cos(a) - .4, rb * math.sin(a) - .4, RING_Z - 6.6), (rb * math.cos(a) + .4, rb * math.sin(a) + .4, RING_Z - 5.6))
        # stiffeners on the girder's faces
        for rr in (RING_R - .72, RING_R + .72):
            t.box((rr * math.cos(a) - .03, rr * math.sin(a) - .03, RING_Z - 1.8), (rr * math.cos(a) + .03, rr * math.sin(a) + .03, RING_Z - .15))

# Two bridge cranes on the ring: twin box girders, end trucks, walkway, trolley with its hoist, operator cab.
for ci, (ub, tv, hook_z) in enumerate(CRANES):
    H = math.sqrt(RING_R ** 2 - ub ** 2)
    zb = RING_Z + .1
    zg0, zg1 = RING_Z + 1.1, RING_Z + 3.3
    with piece(M, f'Crane{ci + 1}', 'VabCranes', default='YellowPaint', interior=True) as t:
        for w in (-1.4, 1.4):
            for k in range(4):
                v0 = -H + .8 + (2 * H - 1.6) * k / 4
                v1 = -H + .8 + (2 * H - 1.6) * (k + 1) / 4
                t.box((ub + w - .4, v0 + .01, zg0), (ub + w + .4, v1 - .01, zg1))
                with t.surface('BareSteel'):                                    # trolley rail on top
                    t.box((ub + w - .06, v0 + .01, zg1), (ub + w + .06, v1 - .01, zg1 + .12))
        for sv in (-1, 1):
            vv = sv * (H - .5)
            t.box((ub - 2.8, vv - .55, zb), (ub + 2.8, vv + .55, zg0 + .4))           # end truck
            with t.surface('BlackPaint'):
                for u in (ub - 2.2, ub + 2.2):
                    t.cylinder((u, vv - .58, zb + .35), (u, vv + .58, zb + .35), .32, 12)
            with t.surface('BluePaint'):
                t.cylinder((ub - 1.5, vv - sv * .6, zb + .7), (ub - 1.5, vv - sv * 1.4, zb + .7), .25, 10)   # travel drive
            with t.surface('HazardPaint'):
                t.box((ub - 2.85, vv - .56, zb), (ub - 2.8, vv + .56, zg0 + .4))
                t.box((ub + 2.8, vv - .56, zb), (ub + 2.85, vv + .56, zg0 + .4))
        # walkway on the outer side of one girder, with its rail
        wu = ub + 1.4 + .4
        with t.surface('Galvanised'):
            for k in range(4):
                v0 = -H + 1.5 + (2 * H - 3.0) * k / 4
                v1 = -H + 1.5 + (2 * H - 3.0) * (k + 1) / 4
                t.box((wu, v0 + .01, zg0 + .6), (wu + .9, v1 - .01, zg0 + .66))
                railing(t, [(wu + .88, v0 + .01, zg0 + .66), (wu + .88, v1 - .01, zg0 + .66)], toe=True, post=2.5)
        # trolley
        tz = zg1 + .12
        t.box((ub - 2.0, tv - 1.8, tz), (ub + 2.0, tv + 1.8, tz + .45))
        with t.surface('GreyPaint'):
            t.cylinder((ub - 1.3, tv, tz + 1.15), (ub + 1.1, tv, tz + 1.15), .65, 16)          # rope drum
            t.box((ub - 1.5, tv - .9, tz + .45), (ub - 1.3, tv + .9, tz + 1.9))
            t.box((ub + 1.1, tv - .9, tz + .45), (ub + 1.3, tv + .9, tz + 1.9))
        with t.surface('BluePaint'):
            t.cylinder((ub + 1.3, tv + 1.0, tz + 1.1), (ub + 2.1, tv + 1.0, tz + 1.1), .38, 12)     # hoist motor
            t.box((ub + 1.3, tv - .2, tz + .45), (ub + 1.9, tv + .75, tz + 1.6))                # gearbox
        with t.surface('BlackPaint'):
            for u in (ub - 1.4, ub + 1.4):
                for sv in (-1, 1):
                    t.cylinder((u - .12, tv + sv * 1.4, tz - .05), (u + .12, tv + sv * 1.4, tz - .05), .25, 10)
        with t.surface('StencilYellow'):
            t.box((ub - 2.02, tv - 1.2, tz + .05), (ub - 2.0, tv + 1.2, tz + .4))
        with t.surface('StencilYellow'):                                                 # capacity plates on the girders
            for sv in (-1, 1):
                t.box((ub - 1.82, sv * 6 - 2.0, zg0 + .5), (ub - 1.8, sv * 6 + 2.0, zg0 + 1.6))
        # operator cab under the girders near one end
        cv = -math.copysign(H - 5.0, tv)
        with t.surface('WhitePaint'):
            t.box((ub - 1.1, cv - 1.0, zg0 - 2.5), (ub + 1.1, cv + 1.0, zg0))
        with t.surface('DarkGlass'):
            t.box((ub - 1.12, cv - .85, zg0 - 1.9), (ub + 1.12, cv + .85, zg0 - .6))
            t.box((ub - .95, cv - 1.02, zg0 - 1.9), (ub + .95, cv + 1.02, zg0 - .6))
        with t.surface('LampAlways'):                                                   # floods under the girders
            for sv in (-1, 0, 1):
                t.box((ub - .5, sv * H * .55 - .3, zg0 - .08), (ub + .5, sv * H * .55 + .3, zg0))
        # crane 2's hook parked high on short ropes, its block and hook
        drum = (ub, tv, tz + .5)
        if ci == 1:
            for du_, dv_ in ((-.25, -.12), (.25, -.12), (-.25, .12), (.25, .12)):
                t.cylinder((ub + du_, tv + dv_, hook_z + 1.2), (ub + du_, tv + dv_, tz + .5), .03, 6)
            with t.surface('YellowPaint'):
                t.box((ub - .5, tv - .35, hook_z + .6), (ub + .5, tv + .35, hook_z + 1.4))
            with t.surface('CastIron'):
                t.cylinder((ub, tv, hook_z + .2), (ub, tv, hook_z + .6), .12, 8)
                t.sweep([(ub, tv + .0, hook_z + .2), (ub, tv + .15, hook_z - .1), (ub, tv + .05, hook_z - .35), (ub, tv - .2, hook_z - .25)],
                        [(-.08, -.08), (.08, -.08), (.08, .08), (-.08, .08)], [(1, 0, 0)] * 4)

# Crane 1's hook block on long ropes with a lifting beam: its own piece, swayed by the game about the ropes' top.
ub, tv, hook_z = CRANES[0]
PIVOT_Z = RING_Z + 3.3 + .12 + .5
with piece(M, 'CraneHook', 'VabCranes', default='YellowPaint', interior=True, moves='crane-hook',
           pivot=site(ub, tv, PIVOT_Z)) as t:
    top = hook_z + 4.6
    with t.surface('BareSteel'):
        for du_, dv_ in ((-.3, -.14), (.3, -.14), (-.3, .14), (.3, .14)):
            t.cylinder((ub + du_, tv + dv_, top), (ub + du_, tv + dv_, PIVOT_Z), .035, 6)
    t.box((ub - .6, tv - .4, top - 1.4), (ub + .6, tv + .4, top))                          # sheave block
    with t.surface('HazardPaint'):
        t.box((ub - .62, tv - .42, top - .35), (ub + .62, tv + .42, top - .2))
    with t.surface('CastIron'):
        t.cylinder((ub, tv, top - 1.9), (ub, tv, top - 1.4), .16, 10)
        hz = top - 1.9
        t.sweep([(ub, tv, hz), (ub, tv + .25, hz - .35), (ub, tv + .1, hz - .7), (ub, tv - .25, hz - .6), (ub, tv - .32, hz - .38)],
                [(-.11, -.11), (.11, -.11), (.11, .11), (-.11, .11)], [(1, 0, 0)] * 5)
    # slings from the hook to the beam's ends, the beam, and the short slings below it
    bz = hook_z + .6
    with t.surface('RubberBlack'):
        for su in (-1, 1):
            t.cylinder((ub, tv + .1, hz - .55), (ub + su * 2.6, tv, bz + .2), .04, 6)
    t.box((ub - 3.0, tv - .22, bz - .2), (ub + 3.0, tv + .22, bz + .2))
    with t.surface('StencilYellow'):
        t.box((ub - 1.5, tv - .23, bz - .18), (ub + 1.5, tv + .23, bz + .18))
    with t.surface('CastIron'):
        for su in (-1, 1):
            t.cylinder((ub + su * 2.6, tv, bz - .2), (ub + su * 2.6, tv, bz - .6), .05, 6)
            t.box((ub + su * 2.6 - .1, tv - .1, hook_z), (ub + su * 2.6 + .1, tv + .1, bz - .55))

# The door leaves, stacked on two beams over the ring by the opening.
with piece(M, 'DoorLeaves', 'WhiteSteel', interior=True) as t:
    for u in (15.2, 18.8):
        Hh = math.sqrt(RING_R ** 2 - u * u) - .2
        for k in range(2):
            t.box((u - .3, -Hh + k * Hh, RING_Z), (u + .3, -Hh + (k + 1) * Hh - .01, RING_Z + .9))
    for k, u in enumerate((15.3, 16.2, 17.1, 18.0)):
        for half in (-1, 1):
            v0, v1 = sorted((0.02 * half, 10.0 * half))
            t.box((u, v0, RING_Z + .9), (u + .7, v1, RING_Z + 5.9))
            for z in (1.6, 3.4, 5.2):
                t.box((u - .06, v0, RING_Z + z), (u + .76, v1, RING_Z + z + .2))

# =====================================================================================================================
# Shop floor. Builders work in local frames (x forward, y left, z up from the floor) placed with local(t, u, v, z, yaw).
def cradle(c, x, R, axis_z, half=1.0):
    """A yellow saddle cradle under a horizontal cylinder of radius R at height axis_z, at local x; on casters."""
    w = .25
    sad = R + .04
    with local(c, 0, 0, axis_z) as a:
        with a.surface('RubberBlack'):
            hoop(a, x - w, x + w, R, R + .04, -math.radians(50), math.radians(50), 8)
        with a.surface('YellowPaint'):
            hoop(a, x - w - .05, x + w + .05, sad, sad + .3, -math.radians(52), math.radians(52), 8)
    with c.surface('YellowPaint'):
        # the saddle's frame: two posts from the base to the saddle's ends, a base beam, a cross tie
        ys = sad * math.sin(math.radians(50))
        ze = axis_z - sad * math.cos(math.radians(50))
        for sy in (-1, 1):
            c.box((x - w, sy * (ys + .25) - .18, .32), (x + w, sy * (ys + .25) + .18, ze + .15))
        c.box((x - w - .1, -(ys + .6), .32), (x + w + .1, ys + .6, .62))
        c.box((x - w, -.12, .62), (x + w, .12, axis_z - sad - .25))
    with c.surface('StencilYellow'):
        c.box((x + w + .1, -.7, .35), (x + w + .12, .7, .6))
    with c.surface('BlackPaint'):
        for sy in (-1, 1):
            c.box((x - .12, sy * (ys + .45) - .1, .28), (x + .12, sy * (ys + .45) + .1, .32))
            c.cylinder((x - .07, sy * (ys + .45), .16), (x + .07, sy * (ys + .45), .16), .15, 10)


def stage_core(c):
    """The core stage, 4.4 m across and 14 m long, lying on two cradles: bare aluminium barrel with its aft end open on
    the ring frames and the aft dome, the forward skirt and dome closed, foam on part of it, a cable tunnel along the top."""
    R, Lg, az = 2.2, 14.0, 3.2
    with local(c, 0, 0, az) as s:
        with s.surface('Aluminium'):
            xrevolve(s, [(R - .06, 0), (R, 0), (R, 11.6), (R - .06, 11.6)])
            for x in (.15, 1.2, 2.3):
                xrevolve(s, [(R - .28, x), (R - .06, x), (R - .06, x + .1), (R - .28, x + .1)])
            s.lathe([(0, 1.5), (1.2, 1.75), (1.8, 2.2), (R - .06, 2.9), (R - .06, 3.0), (1.6, 3.1), (0, 3.1)], (0, 0, 0), (1, 0, 0), 24)
            for k in range(12):                                         # stringers seen inside the open end
                a = k * math.tau / 12
                s.box((0.05, (R - .14) * math.sin(a) - .04, -(R - .14) * math.cos(a) - .04),
                      (2.4, (R - .14) * math.sin(a) + .04, -(R - .14) * math.cos(a) + .04))
        with s.surface('PanelPlates'):
            xrevolve(s, [(R - .06, 11.6), (R + .015, 11.6), (R + .015, Lg), (R - .06, Lg)])
        with s.surface('WhitePaint'):
            s.lathe([(0, Lg - .6), (R - .06, Lg - .2), (R - .1, Lg - .05), (0, Lg - .05)], (0, 0, 0), (1, 0, 0), 24)
        with s.surface('StencilWhite'):
            xrevolve(s, [(R - .02, 6.6), (R + .02, 6.6), (R + .02, 7.6), (R - .02, 7.6)])
        with s.surface('Insulation'):
            s.revolve([(R - .01, 7.7), (R + .05, 7.7), (R + .05, 11.5), (R - .01, 11.5)], (0, 0, 0), (1, 0, 0), 14,
                      a0=-.3, a1=math.radians(200))
        with s.surface('WhitePaint'):
            s.box((3.0, -.2, R - .05), (13.8, .2, R + .2))                    # cable tunnel along the top
    for x in (2.6, 11.0):
        cradle(c, x, R, az)


def stage_upper(c):
    """The upper stage, 3.6 m across: white tank with its forward dome, the thrust cone wrapped in gold blanket and its
    engine's bell, open where the interstage will go."""
    R, az = 1.8, 2.7
    with local(c, 0, 0, az) as s:
        with s.surface('WhitePaint'):
            xrevolve(s, [(R - .05, 0), (R, 0), (R, 5.6), (R - .05, 5.6)])
            s.lathe([(0, -.9), (1.2, -.7), (R - .05, 0.05), (0, .1)], (0, 0, 0), (1, 0, 0), 24)
        with s.surface('PanelPlates'):
            xrevolve(s, [(R - .05, 4.8), (R + .015, 4.8), (R + .015, 5.6), (R - .05, 5.6)])
        with s.surface('FoilGold'):
            s.lathe([(0, 5.2), (R - .06, 5.5), (1.3, 6.3), (.6, 6.7), (0, 6.7)], (0, 0, 0), (1, 0, 0), 20)
        with s.surface('BurntSteel'):
            bell = [(.2 + .62 * (i / 8) ** .7, 6.7 + 1.5 * i / 8) for i in range(9)]
            loop = [(r_ + .025, x) for r_, x in bell] + [(r_, x) for r_, x in bell[::-1]]
            xrevolve(s, loop, n=20)
        with s.surface('StencilWhite'):
            xrevolve(s, [(R - .02, 2.0), (R + .02, 2.0), (R + .02, 2.8), (R - .02, 2.8)])
        with s.surface('Stainless'):
            for k in range(3):
                a = k * math.tau / 3 + .5
                s.tube_path([(5.4, (R - .2) * math.sin(a), -(R - .2) * math.cos(a)),
                             (6.0, .9 * math.sin(a), -.9 * math.cos(a)), (6.5, .35 * math.sin(a), -.35 * math.cos(a))], .05, 6)
    for x in (.9, 4.6):
        cradle(c, x, R, az)


with piece(M, 'Stages', 'VabMachines', default='YellowPaint', interior=True) as t:
    with local(t, -21.0, 22.8, F0) as c:
        stage_core(c)
    with local(t, -27.0, -16.0, F0) as c:
        stage_upper(c)
cbox(-14.0, 22.8, F0, 14.4, 5.4, 5.6)
cbox(-23.5, -16.0, F0, 9.6, 4.4, 4.6)


def engine(c):
    """A big engine lying on its transport dolly, the bell toward +x: regeneratively cooled bell with hat bands, the
    chamber, two turbopumps with their ducts, the gimbal block, on a yellow frame with a yoke and a bell saddle."""
    az = 1.55
    with local(c, 0, 0, az) as s:
        prof = [(.24 + (1.18 - .24) * ((x - 0.0) / 2.8) ** .62 if x > 0 else .24, x) for x in [i * 2.8 / 12 for i in range(13)]]
        loop = [(r_ + .03, x) for r_, x in prof] + [(r_, x) for r_, x in prof[::-1]]
        with s.surface('Copper'):
            xrevolve(s, loop, n=28)
        with s.surface('BareSteel'):
            for x in (.9, 1.8, 2.7):
                r_ = .24 + (1.18 - .24) * (x / 2.8) ** .62
                xrevolve(s, [(r_ + .02, x - .05), (r_ + .07, x - .05), (r_ + .07, x + .05), (r_ + .02, x + .05)], n=28)
            xrevolve(s, [(.2, -.05), (.4, -.05), (.4, .08), (.2, .08)], n=16)                 # throat ring
        with s.surface('Stainless'):
            s.lathe([(0, -1.15), (.3, -1.1), (.36, -.85), (.36, -.4), (.26, -.05), (0, -.05)], (0, 0, 0), (1, 0, 0), 20)
            s.lathe([(0, -1.5), (.3, -1.45), (.36, -1.2), (0, -1.15)], (0, 0, 0), (1, 0, 0), 16)   # injector dome
        with s.surface('Aluminium'):
            for sy in (-1, 1):
                s.cylinder((-1.9, sy * .62, .25), (-.7, sy * .62, .25), .28, 14)
                s.lathe([(0, -.2), (.42, -.15), (.42, .15), (0, .2)], (-1.3, sy * .62, .25), (0, 0, 1), 14)   # volute
        with s.surface('FoilSilver'):
            for sy in (-1, 1):
                s.tube_path([(-.8, sy * .62, .45), (-.6, sy * .45, .55), (-.4, sy * .2, .45), (-.3, 0, .38)], .09, 8)
                s.tube_path([(-1.75, sy * .62, -.05), (-1.4, sy * .4, -.35), (-.9, sy * .25, -.4), (-.4, sy * .2, -.33)], .07, 8)
        with s.surface('Stainless'):
            for sy in (-1, 1):                                                      # coolant manifold to the bell
                s.tube_path([(-.6, sy * .3, -.3), (-.1, sy * .35, -.42), (.6, sy * .5, -.5), (1.1, sy * .62, -.52)], .045, 6)
        with s.surface('BareSteel'):
            s.box((-1.85, -.28, -.28), (-1.5, .28, .28))                            # gimbal block
            for sy in (-1, 1):                                                     # actuators
                s.cylinder((-1.7, sy * .25, .35), (-.55, sy * .3, .3), .06, 8)
        with s.surface('StencilWhite'):
            s.box((-.8, -.37, -.25), (-.45, -.365, .1))
    # dolly: two base rails, cross beams, a yoke round the chamber, a saddle under the bell, casters, tow bar
    with c.surface('YellowPaint'):
        for sy in (-1, 1):
            c.box((-2.4, sy * .85 - .1, .22), (2.9, sy * .85 + .1, .42))
        for x in (-2.3, -.6, 1.6, 2.8):
            c.box((x - .1, -.95, .22), (x + .1, .95, .42))
        for sy in (-1, 1):
            c.box((-.7, sy * .5 - .08, .42), (-.5, sy * .5 + .08, az - .2))
            c.box((-1.85, sy * .28 - .08, .42), (-1.6, sy * .28 + .08, az - .28))
            c.box((1.5, sy * .75 - .08, .42), (1.7, sy * .75 + .08, az - .6))
    with local(c, 0, 0, az) as s:
        with s.surface('YellowPaint'):
            hoop(s, -.65, -.5, .38, .52, -math.radians(95), math.radians(95), 10)
            rb = .24 + (1.18 - .24) * (1.6 / 2.8) ** .62
            hoop(s, 1.5, 1.7, rb + .05, rb + .2, -math.radians(45), math.radians(45), 8)
        with s.surface('RubberBlack'):
            hoop(s, 1.52, 1.68, rb + .03, rb + .05, -math.radians(42), math.radians(42), 8)
    with c.surface('BlackPaint'):
        for x in (-2.2, 2.7):
            for sy in (-1, 1):
                c.box((x - .12, sy * .85 - .12, .2), (x + .12, sy * .85 + .12, .22))
                c.cylinder((x - .06, sy * .85, .11), (x + .06, sy * .85, .11), .11, 10)
        c.beam((-2.4, 0, .32), (-3.6, 0, .25), .08, .08)
        c.cylinder((-3.62, -.12, .25), (-3.62, .12, .25), .08, 10)


def fairing_half(c):
    """One payload fairing half standing on its stand, bulging toward +x, its open side to -x: white outside, acoustic
    blanket inside, the stand's base, posts along the seam and props."""
    z0 = .45
    zs = [i * .5 for i in range(11)] + [5.0 + 4.6 * (1 - math.cos(math.pi / 2 * i / 7)) for i in range(1, 8)]
    prof = [(2.5 if z <= 5 else max(.08, 2.5 * math.cos(math.pi / 2 * min(1.0, (z - 5) / 4.75)) ** .75), z) for z in zs]
    loop = [(r_, z + z0) for r_, z in prof] + [(max(.02, r_ - .05), z + z0) for r_, z in prof[::-1]]
    with c.surface('WhitePaint'):
        c.revolve(loop, (0, 0, 0), (0, 0, 1), 14, a0=0.0, a1=math.pi)
    loop2 = [(r_ - .06, z + z0) for r_, z in prof if z < 8.4] + [(r_ - .13, z + z0) for r_, z in prof[::-1] if z < 8.4]
    with c.surface('Insulation'):
        c.revolve(loop2, (0, 0, 0), (0, 0, 1), 12, a0=.05, a1=math.pi - .05)
    with c.surface('BluePaint'):
        c.box((-.3, -2.9, 0), (2.8, -2.6, z0))
        c.box((-.3, 2.6, 0), (2.8, 2.9, z0))
        c.box((-.3, -2.9, 0), (0.0, 2.9, z0))
        c.box((2.5, -2.9, 0), (2.8, 2.9, z0))
        for sy in (-1, 1):
            c.box((-.32, sy * 2.55 - .1, z0), (-.12, sy * 2.55 + .1, 6.2))
            c.beam((-.22, sy * 2.75, z0), (-1.9, sy * 2.75, 0.0), .12, .12)
            c.beam((-.22, sy * 2.55, 5.0), (-1.9, sy * 2.75, 0.05), .12, .12)
            c.box((-2.1, sy * 2.75 - .2, 0), (-1.7, sy * 2.75 + .2, .1))
    with c.surface('StencilYellow'):
        c.box((-.33, -1.0, .1), (-.31, 1.0, .4))


with piece(M, 'Hardware', 'VabMachines', default='YellowPaint', interior=True) as t:
    with local(t, -24.0, 14.0, F0) as c:
        engine(c)
    with local(t, 9.5, 21.9, F0, -90) as c:
        fairing_half(c)
    with local(t, 9.5, 28.4, F0, 90) as c:
        fairing_half(c)
cbox(-23.75, 14.0, F0, 6.7, 2.6, 2.8)
cbox(9.5, 20.6, F0, 5.8, 3.0, 10.0)
cbox(9.5, 29.7, F0, 5.8, 3.0, 10.0)


def payload_tent(c):
    """A clean tent 6 x 6 m, open toward -x with its curtain rolled up, over a satellite on its adapter and stand."""
    W, Ht = 3.0, 4.4
    with c.surface('Aluminium'):
        for x in (-W, 0.0, W):
            for y in (-W, W):
                c.box((x - .05, y - .05, 0), (x + .05, y + .05, Ht))
        for y in (-W, 0.0, W):
            c.box((W - .05, y - .05, 0), (W + .05, y + .05, Ht))
        for y in (-W, W):
            c.box((-W, y - .05, Ht - .1), (W, y + .05, Ht))
        for x in (-W, W):
            c.box((x - .05, -W, Ht - .1), (x + .05, W, Ht))
    with c.surface('PlasticWhite'):
        for y in (-W, W):
            c.box((-W, y - .015, .05), (W, y + .015, Ht - .1))
        c.box((W - .015, -W, .05), (W + .015, W, Ht - .1))
        c.box((-W, -W, Ht), (W, W, Ht + .03))
        c.cylinder((-W - .08, -W + .1, Ht - .3), (-W - .08, W - .1, Ht - .3), .16, 10)        # the rolled curtain
        c.box((W - 1.6, -.9, Ht + .03), (W - .2, .9, Ht + .55))                               # fan filter unit
    with c.surface('Grille'):
        c.box((W - 1.5, -.8, Ht + .55), (W - .3, .8, Ht + .57))
    with c.surface('BluePaint'):                                                               # payload stand
        c.box((-.9, -.9, 0), (.9, .9, .7))
    with c.surface('Aluminium'):
        c.cylinder((0, 0, .7), (0, 0, 1.15), .85, 20, r1=.62)
    with c.surface('FoilGold'):
        c.box((-.8, -.8, 1.15), (.8, .8, 3.05))
    with c.surface('FoilSilver'):
        c.box((-.82, -.6, 1.3), (.82, .6, 1.5))
        c.cylinder((0, 0, 3.05), (0, 0, 3.4), .25, 12)
    with c.surface('SolarCells'):
        for sy in (-1, 1):
            for k in range(3):
                y = sy * (.83 + k * .05)
                lo, hi = sorted((y, y + sy * .035))
                c.box((-.75, lo, 1.25), (.75, hi, 2.95))
    with c.surface('WhitePaint'):
        c.lathe([(0, 3.4), (.15, 3.42), (.7, 3.62), (.72, 3.66), (0, 3.52)], (0, 0, 0), (0, 0, 1), 18)
    with c.surface('Stainless'):
        for k in range(4):
            a = k * math.pi / 2 + math.pi / 4
            c.cylinder((.85 * math.cos(a), .85 * math.sin(a), 1.2), (.85 * math.cos(a), .85 * math.sin(a), 1.05), .05, 6, r1=.08)


with piece(M, 'Tent', 'VabMachines', default='PlasticWhite', interior=True) as t:
    with local(t, 23.0, -16.5, F0) as c:
        payload_tent(c)
for y in (-3.0, 3.0):
    cbox(23.0, -16.5 + y, F0, 6.1, .2, 4.4)
cbox(26.0, -16.5, F0, .2, 6.1, 4.4)
cbox(23.0, -16.5, F0, 1.8, 1.8, 3.6)

# Foreman's office in glass: steel sill, posts, roof; glass between; a doorway toward the hall.
OF = (20.0, 27.0, 14.6, 20.0)                         # u0, u1, v0, v1
OH = 2.6
DOOR = (16.4, 17.4)
with piece(M, 'Office', 'GreySteel', interior=True) as t:
    u0, u1, v0, v1 = OF
    for (a, b) in (((u0, v0), (u1, v0)), ((u1, v0), (u1, v1)), ((u1, v1), (u0, v1)), ((u0, v1), (u0, v0))):
        L_ = math.dist(a, b)
        n = max(1, round(L_ / 1.4))
        for i in range(n + 1):
            p = lay.lerp((*a, 0), (*b, 0), i / n)
            if a[0] == u0 and b[0] == u0 and DOOR[0] - .1 < p[1] < DOOR[1] + .1:
                continue
            t.box((p[0] - .05, p[1] - .05, F0), (p[0] + .05, p[1] + .05, F0 + OH))
        if not (a[0] == u0 and b[0] == u0):
            t.beam((a[0], a[1], F0 + .07), (b[0], b[1], F0 + .07), .1, .14)
        t.beam((a[0], a[1], F0 + OH - .06), (b[0], b[1], F0 + OH - .06), .12, .12)
        t.beam((a[0], a[1], F0 + .95), (b[0], b[1], F0 + .95), .05, .05)
    for v0_, v1_ in ((v0, DOOR[0]), (DOOR[1], v1)):
        t.beam((u0, v0_, F0 + .07), (u0, v1_, F0 + .07), .1, .14)
    for v in DOOR:
        t.box((u0 - .06, v - .05, F0), (u0 + .06, v + .05, F0 + 2.1))
    t.box((u0 - .06, DOOR[0], F0 + 2.05), (u0 + .06, DOOR[1], F0 + 2.15))
    t.box((u0 - .15, v0 - .15, F0 + OH), (u1 + .15, v1 + .15, F0 + OH + .12))
    t.box((u0 - .2, v0 - .2, F0 + OH + .12), (u1 + .2, v1 + .2, F0 + OH + .32))
with M.piece('OfficeGlass', 'Glass', interior=True) as s:
    u0, u1, v0, v1 = OF
    P = lambda u, v: site(u, v, 0)
    kit.glass_wall(M, s, P(u0, v0), P(u1, v0), F0 + .14, F0 + OH - .12)
    kit.glass_wall(M, s, P(u1, v0), P(u1, v1), F0 + .14, F0 + OH - .12)
    kit.glass_wall(M, s, P(u1, v1), P(u0, v1), F0 + .14, F0 + OH - .12)
    kit.glass_wall(M, s, P(u0, v1), P(u0, DOOR[1] + .05), F0 + .14, F0 + OH - .12)
    kit.glass_wall(M, s, P(u0, DOOR[0] - .05), P(u0, v0), F0 + .14, F0 + OH - .12)
    kit.glass_wall(M, s, P(u0, DOOR[0]), P(u0, DOOR[1]), F0 + 2.15, F0 + OH - .12, collider=False)
with piece(M, 'OfficeFurniture', 'Props', interior=True, cell='Laminate') as t:
    u0, u1, v0, v1 = OF
    t.box((u1 - .75, v0 + .5, F0 + .48), (u1 - .1, v0 + 3.2, F0 + .52))                     # desk along the east wall
    for v in (v0 + .55, v0 + 3.15):
        for u in (u1 - .7, u1 - .15):
            with t.cell('PaintedGreyMetal'):
                t.box((u - .03, v - .03, F0), (u + .03, v + .03, F0 + .48))
    with t.cell('PaintedGreyMetal'):
        for k in range(3):                                                                   # filing cabinets
            t.box((u0 + .3 + k * .5, v1 - .55, F0), (u0 + .75 + k * .5, v1 - .1, F0 + .85))
    with t.cell('Labels'):
        for k in range(3):
            t.box((u0 + .35 + k * .5, v1 - .56, F0 + .55), (u0 + .7 + k * .5, v1 - .55, F0 + .7))
    t.box((u0 + 2.2, v0 + 1.6, F0 + .46), (u0 + 3.8, v0 + 2.6, F0 + .5))                     # plan table
    with t.cell('PaintedGreyMetal'):
        for u in (u0 + 2.3, u0 + 3.7):
            for v in (v0 + 1.7, v0 + 2.5):
                t.box((u - .03, v - .03, F0), (u + .03, v + .03, F0 + .46))
    with t.cell('PrintedPaper'):
        t.box((u0 + 2.5, v0 + 1.8, F0 + .5), (u0 + 3.3, v0 + 2.4, F0 + .51))
    with t.cell('Whiteboard'):
        t.box((u0 + 4.6, v1 - .25, F0 + .8), (u0 + 6.2, v1 - .2, F0 + 1.8))
    with t.cell('PaintedGreyMetal'):
        for u in (u0 + 4.7, u0 + 6.1):
            t.box((u - .03, v1 - .26, F0), (u + .03, v1 - .2, F0 + .8))
    with t.cell('Corkboard'):
        t.box((u1 - .2, v0 + 3.6, F0 + .9), (u1 - .15, v0 + 5.0, F0 + 1.7))
cbox(OF[1] - .42, OF[2] + 1.85, F0, .7, 2.8, .52)
cbox(OF[0] + .9, OF[3] - .33, F0, 1.6, .5, .85)
cbox(OF[0] + 3.0, OF[2] + 2.1, F0, 1.6, 1.0, .5)
cbox(OF[0] + 5.4, OF[3] - .23, F0, 1.7, .2, 1.8)
M.place('Chair', site(OF[1] - 1.1, OF[2] + 1.6, F0), YAW + 5)
M.place('Monitor', site(OF[1] - .4, OF[2] + 1.6, F0 + .52), YAW + 180)
M.place('Keyboard', site(OF[1] - .6, OF[2] + 1.55, F0 + .52), YAW + 180)
M.place('DeskPhone', site(OF[1] - .45, OF[2] + 2.6, F0 + .52), YAW + 200)
M.place('Bin', site(OF[1] - .35, OF[2] + 3.6, F0), YAW)
M.place('Chair', site(OF[0] + 3.0, OF[2] + 1.0, F0), YAW + 95)
M.desk(site(OF[1] - .45, OF[2] + .9, F0 + .52), YAW + 180)


def racking(c, bays, bay=4.0, depth=1.1, levels=(1.5, 3.0, 4.4)):
    """Pallet racking along +y: blue upright frames with lacing, orange beams, galvanised decks."""
    ys = [bay * k for k in range(bays + 1)]
    with c.surface('BluePaint'):
        for y in ys:
            for x in (0.0, depth):
                c.box((x - .05, y - .05, 0), (x + .05, y + .05, levels[-1] + .5))
                c.box((x - .12, y - .12, 0), (x + .12, y + .12, .02))
            for k in range(6):
                z0 = .2 + k * .8
                c.beam((0, y, z0), (depth, y, z0 + .8), .04, .04, up=(0, 1, 0))
            c.box((0, y - .03, .1), (depth, y + .03, .16))
    for z in levels:
        with c.surface('OrangePaint'):
            for x in (0.0, depth):
                for a, b in zip(ys, ys[1:]):
                    c.box((x - .05, a + .05, z - .14), (x + .05, b - .05, z))
        with c.surface('Galvanised'):
            for a, b in zip(ys, ys[1:]):
                c.box((.05, a + .05, z), (depth - .05, b - .05, z + .03))


def forklift(c):
    """A counterbalanced forklift, forks toward +x: yellow body, black counterweight, overhead guard, mast, forks."""
    with c.surface('YellowPaint'):
        c.box((-1.2, -.55, .25), (.8, .55, 1.05))
        c.box((-.3, -.55, 1.05), (.8, .55, 1.15))
        for x in (-1.1, .75):
            for y in (-.5, .5):
                c.box((x - .04, y - .04, 1.05), (x + .04, y + .04, 2.1))
        c.box((-1.15, -.55, 2.05), (.8, .55, 2.12))
        for k in range(5):
            c.box((-1.0 + k * .4, -.55, 2.06), (-.95 + k * .4, .55, 2.12))
    with c.surface('BlackPaint'):
        c.box((-1.45, -.56, .25), (-1.15, .56, 1.15))
        c.beam((-.1, 0, 1.15), (.1, 0, 1.55), .05, .05)
        c.cylinder((.12, 0, 1.6), (.16, 0, 1.5), .17, 12)
        for y in (-.32, .32):
            c.box((1.12, y - .05, .05), (2.25, y + .05, .1))
            c.box((1.05, y - .05, .05), (1.12, y + .05, 1.0))
    with c.surface('GreyPaint'):
        for y in (-.42, .42):
            c.box((.9, y - .06, .1), (1.02, y + .06, 2.3))
        c.box((1.0, -.45, .7), (1.05, .45, 1.1))
        c.box((.95, -.45, 2.2), (1.02, .45, 2.3))
    with c.surface('PlasticBlack'):
        c.box((-.75, -.3, 1.05), (-.25, .3, 1.15))
        c.box((-.8, -.3, 1.15), (-.7, .3, 1.6))
    with c.surface('GreyPaint'):
        c.cylinder((-1.4, -.18, 1.35), (-1.4, .18, 1.35), .17, 10)                          # gas bottle
    with c.surface('RubberBlack'):
        for x, r_ in ((.55, .32), (-.85, .26)):
            for y in (-.47, .47):
                c.cylinder((x, y - .13, r_), (x, y + .13, r_), r_, 14)
    with c.surface('WarningLight'):
        c.cylinder((-.9, .3, 2.12), (-.9, .3, 2.24), .06, 8)


def tug(c):
    """A low tow tractor, front toward +x: orange body, seat, steering, tow hitch at the back."""
    with c.surface('OrangePaint'):
        c.box((-1.5, -.75, .3), (1.5, .75, .9))
        c.hull([(x, y, z) for x in (.9, 1.6) for y in (-.75, .75) for z in (.3, .9 if x < 1 else .7)])
    with c.surface('BlackPaint'):
        c.box((-1.62, -.6, .35), (-1.5, .6, .6))
        c.box((-1.85, -.1, .4), (-1.62, .1, .48))
        c.box((-.6, -.4, .9), (.1, .4, 1.0))
        c.box((-.65, -.4, 1.0), (-.55, .4, 1.45))
        c.beam((.4, 0, .9), (.25, 0, 1.3), .05, .05)
        c.cylinder((.24, 0, 1.33), (.27, 0, 1.25), .2, 12)
    with c.surface('RubberBlack'):
        for x in (-1.0, 1.0):
            for y in (-.72, .72):
                c.cylinder((x, y - .14, .3), (x, y + .14, .3), .3, 14)
    with c.surface('LampAlways'):
        for y in (-.5, .5):
            c.box((1.5, y - .1, .7), (1.62, y + .1, .78))


def scaffold(c, lx, ly, hz):
    """A rolling aluminium scaffold tower with its platform at hz, toe boards and a rail."""
    with c.surface('Aluminium'):
        for x in (0.0, lx):
            for y in (0.0, ly):
                c.box((x - .03, y - .03, .2), (x + .03, y + .03, hz + 1.0))
        for z in [.3 + .5 * k for k in range(int(hz / .5) + 1)] + [hz + .5, hz + 1.0]:
            for x in (0.0, lx):
                c.box((x - .02, 0, z - .02), (x + .02, ly, z + .02))
        for k in range(int(hz / 1.0)):
            z = .3 + k * 1.0
            for y in (0.0, ly):
                c.beam((0, y, z), (lx, y, z + 1.0), .03, .03, up=(0, 1, 0))
    with c.surface('TreadPlate'):
        c.box((0.05, 0.05, hz - .04), (lx - .05, ly - .05, hz))
    with c.surface('Wood'):
        for y in (0.0, ly):
            c.box((0, y - .015, hz), (lx, y + .015, hz + .15))
    with c.surface('RubberBlack'):
        for x in (0.0, lx):
            for y in (0.0, ly):
                c.cylinder((x - .05, y, .1), (x + .05, y, .1), .1, 10)


def stepladder(c, h=1.8):
    with c.surface('YellowPaint'):
        for y in (-.25, .25):
            c.beam((0, y, 0), (.25, y, h), .05, .06, up=(1, 0, 0))
            c.beam((.75, y, 0), (.3, y, h), .04, .05, up=(1, 0, 0))
        for k in range(1, 6):
            f = k / 6
            c.box((.25 * f - .06, -.25, h * f - .02), (.25 * f + .06, .25, h * f + .01))
        c.box((.15, -.27, h - .02), (.42, .27, h + .06))


def gas_rack(c, n=5):
    """A rack of gas bottles chained to a frame: oxygen, nitrogen, argon, helium colours."""
    cols = ['GreenPaint', 'GreyPaint', 'BluePaint', 'BlackPaint', 'GreyPaint', 'GreenPaint']
    with c.surface('GreyPaint'):
        c.box((-.1, -.05, 0), (n * .3 + .1, .05, 1.3))
        c.box((-.1, -.3, 0), (n * .3 + .1, .3, .05))
    for k in range(n):
        x = .15 + k * .3
        with c.surface(cols[k % len(cols)]):
            c.cylinder((x, .17, .05), (x, .17, 1.25), .11, 10)
            c.lathe([(0, 1.25), (.11, 1.25), (.06, 1.38), (0, 1.4)], (x, .17, 0), (0, 0, 1), 10)
        with c.surface('Brass'):
            c.cylinder((x, .17, 1.4), (x, .17, 1.5), .03, 6)
    with c.surface('BareSteel'):
        for z in (.5, 1.05):
            c.box((-.05, .27, z), (n * .3 + .05, .29, z + .03))


def hose_cabinet(c):
    """A red fire hose cabinet with a glass door, on a column's face (its back at x = 0, facing +x)."""
    with c.surface('RedPaint'):
        c.box((0, -.35, 0), (.25, .35, .9))
    with c.surface('DarkGlass'):
        c.box((.25, -.3, .08), (.26, .3, .82))
    with c.surface('RubberHose'):
        c.cylinder((.12, -.22, .45), (.12, .22, .45), .25, 14)
    with c.surface('StencilWhite'):
        c.box((.255, -.25, .84), (.262, .25, .88))


def work_lamp(c, h=3.2):
    """A tripod work lamp with two heads."""
    with c.surface('BlackPaint'):
        for k in range(3):
            a = k * math.tau / 3
            c.beam((0, 0, 1.0), (.7 * math.cos(a), .7 * math.sin(a), 0), .035, .035)
        c.box((-.025, -.025, .9), (.025, .025, h))
        c.box((-.03, -.45, h - .03), (.03, .45, h + .03))
        for y in (-.35, .35):
            c.box((-.08, y - .18, h - .15), (.12, y + .18, h + .18))
    with c.surface('LampAlways'):
        for y in (-.35, .35):
            c.box((.12, y - .15, h - .12), (.14, y + .15, h + .15))
    with c.surface('RubberBlack'):
        c.tube_path([(0, 0, .95), (.2, .3, .4), (.5, .9, .02), (1.5, 1.2, .02)], .015, 5)


with piece(M, 'ShopFloor', 'VabMachines', default='GreyPaint', interior=True) as t:
    with local(t, -32.05, -8.0, F0) as c:
        racking(c, 4)
    with local(t, 30.4, -14.1, F0, 180) as c:
        forklift(c)
    with local(t, -27.5, 11.6, F0) as c:
        tug(c)
    with local(t, -14.3, 19.0, F0) as c:
        scaffold(c, 2.6, 1.4, 3.6)
    with local(t, -24.3, -12.0, F0) as c:
        scaffold(c, 2.6, 1.2, 3.0)
    with local(t, -6.5, 18.6, F0, 200) as c:
        stepladder(c)
    with local(t, -19.4, -20.8, F0, 75) as c:
        stepladder(c, 1.4)
    with local(t, 20.6, 21.0, F0) as c:
        gas_rack(c, 6)
    with local(t, -28.5, 16.6, F0, -60) as c:
        gas_rack(c, 4)
    for u, sv in ((-16.5, 1), (-16.5, -1), (13.5, 1), (13.5, -1), (-9.5, 1)):
        with local(t, u, sv * (GO - .4 + .15), F0 + .55, 90 * sv) as c:
            hose_cabinet(c)
    for u, v, yaw in ((-11.3, 18.0, -120), (-18.6, -11.4, 150)):
        with local(t, u, v, F0, yaw) as c:
            work_lamp(c)
lcol((-32.1, -8.05, F0), (-30.9, 8.05, F0 + 4.9))
cbox(30.4 - .35, -14.1, F0, 3.6, 1.15, 2.2)
cbox(-27.6, 11.6, F0, 3.6, 1.6, 1.4)
cbox(-13.0, 19.7, F0, 2.7, 1.5, 4.6)
cbox(-23.0, -11.4, F0, 2.7, 1.3, 4.0)
cbox(21.5, 21.2, F0, 2.0, .6, 1.5)

# Gallery services: hose reels by the gates with their hoses parked on the rail, cable trays under the outer edge,
# lamp posts with their heads over the walkway.
with piece(M, 'GalleryKit', 'VabMachines', default='RedPaint', interior=True) as t:
    for sg in (-1, 1):
        for g in (-5.0, 3.0):
            ru, rv = g, sg * (GI + 1.3)
            with t.surface('RedPaint'):
                for du_ in (-.35, .35):
                    t.box((ru + du_ - .04, rv - .35, D), (ru + du_ + .04, rv + .35, D + .1))
                    t.beam((ru + du_, rv - .3, D + .1), (ru + du_, rv, D + .75), .04, .05)
                    t.beam((ru + du_, rv + .3, D + .1), (ru + du_, rv, D + .75), .04, .05)
                    t.cylinder((ru + du_ - .02, rv, D + .75), (ru + du_ + .02, rv, D + .75), .45, 14)
            with t.surface('RubberHose'):
                t.cylinder((ru - .3, rv, D + .75), (ru + .3, rv, D + .75), .36, 14)
                vi = sg * (GI + .1)
                t.tube_path([(ru + .3, rv - sg * .1, D + .42), (ru + .7, rv - sg * .45, D + .05), (ru + 1.2, vi + sg * .3, D + .05),
                             (ru + 1.5, vi + sg * .08, D + .3), (ru + 1.55, vi + sg * .06, D + .8)], .04, 6)
            with t.surface('Brass'):
                t.cylinder((ru + 1.55, vi + sg * .06, D + .8), (ru + 1.55, vi + sg * .06, D + .95), .055, 8)
        # cable trays: ladder trays under the outer edge with cables in them
        with t.surface('Galvanised'):
            for u0 in (-16.0, -6.0, 4.0):
                v = sg * (GO - 1.0)
                lo, hi = sorted((v - .3, v + .3))
                t.box((u0, lo, D - .95), (u0 + 9.5, lo + .03, D - .8))
                t.box((u0, hi - .03, D - .95), (u0 + 9.5, hi, D - .8))
                for k in range(19):
                    t.box((u0 + .25 + k * .5, lo, D - .95), (u0 + .29 + k * .5, hi, D - .93))
        with t.surface('RubberBlack'):
            v = sg * (GO - 1.0)
            for dv_ in (-.15, -.05, .05, .15):
                for u0 in (-16.0, -6.0, 4.0):
                    t.cylinder((u0, v + dv_, D - .88), (u0 + 9.5, v + dv_, D - .88), .035, 6)
        # lamp posts on the outer rail with a head over the walkway
        for u in (-12.0, 0.0, 10.0):
            with t.surface('GreyPaint'):
                t.box((u - .05, sg * (GO - .2) - .05, D), (u + .05, sg * (GO - .2) + .05, D + 3.5))
                t.beam((u, sg * (GO - .2), D + 3.45), (u, sg * (GO - 2.6), D + 3.45), .06, .08)
                t.box((u - .3, sg * (GO - 2.8) - .2, D + 3.25), (u + .3, sg * (GO - 2.8) + .2, D + 3.45))
            with t.surface('LampAlways'):
                t.box((u - .26, sg * (GO - 2.8) - .16, D + 3.22), (u + .26, sg * (GO - 2.8) + .16, D + 3.25))

# Safety board by the door from Mission Control, a sign over that door, fire signs over the hose cabinets (Signs).
SB = (-12.6, -22.1, -48.0)
with piece(M, 'Boards', 'Props', interior=True, cell='PaintedGreenMetal') as t:
    with local(t, SB[0], SB[1], F0, SB[2]) as c:
        for y in (-.95, .95):
            c.box((-.04, y - .04, 0), (.04, y + .04, 2.2))
        c.box((-.05, -1.0, .9), (.0, 1.0, 2.2))
with piece(M, 'Signs', 'Signs', interior=True) as t:
    with local(t, SB[0], SB[1], F0, SB[2]) as c:
        with c.cell('VehicleAssembly'):
            c.box((0, -.9, 1.8), (.01, .9, 2.15))
        for k, name in enumerate(('HardHat', 'HearingProtection', 'Danger', 'FirstAid')):
            with c.cell(name):
                y = -.72 + k * .48
                c.box((0, y - .2, 1.15), (.01, y + .2, 1.55))
    for u, sv in ((-16.5, 1), (-16.5, -1), (13.5, 1), (13.5, -1), (-9.5, 1)):
        with local(t, u, sv * (GO - .4 + .15), F0 + 1.6, 90 * sv) as c:
            with c.cell('FireExtinguisher'):
                c.box((0, -.2, 0), (.01, .2, .4))
    for sg in (-1, 1):                                                   # direction plates at the stairs' feet
        with local(t, STAIR_U + 1.7, sg * (STAIR_FOOT - .4), F0, 0) as c:
            with c.cell('ToMissionControlL' if sg < 0 else 'ToVabR'):
                c.box((0, -.6, 1.9), (.01, .6, 2.2))
cbox(SB[0], SB[1], F0, .2, 2.0, 2.2, SB[2])
with piece(M, 'SignPosts', 'GreySteel', interior=True) as t:
    for sg in (-1, 1):
        t.box((STAIR_U + 1.65, sg * (STAIR_FOOT - .4) - .03, F0), (STAIR_U + 1.71, sg * (STAIR_FOOT - .4) + .03, F0 + 2.2))

# Hall lamps: fittings under the ring girder, glowing after dusk.
with piece(M, 'HallLamps', 'Props', interior=True, cell='BlackPlastic') as t:
    for k in range(16):
        a = k * math.tau / 16
        r_ = RING_R - .3
        with local(t, r_ * math.cos(a), r_ * math.sin(a), RING_Z - 1.8, math.degrees(a)) as c:
            c.box((-.45, -.35, -.5), (.45, .35, 0))
            with c.cell('LampGlow'):
                c.box((-.4, -.3, -.53), (.4, .3, -.5))

# =====================================================================================================================
# Props this module owns (Props atlas; local frame: origin on the floor, front facing +x).
with M.prop('ToolChest', 'Props', cell='SafetyRed') as s:
    s.box((-.3, -.45, 0), (.3, .45, .62))
    with s.cell('BlackPlastic'):
        s.box((-.31, -.46, .62), (.31, .46, .7))
    with s.cell('Vents'):
        for z0, z1 in ((.05, .2), (.24, .39), (.43, .58)):
            s.box((.3, -.42, z0), (.315, .42, z1))
with M.prop('Cone', 'Props', cell='SafetyOrange') as s:
    s.cylinder((0, 0, .02), (0, 0, .45), .14, 6, r1=.025)
    with s.cell('Rubber'):
        s.box((-.17, -.17, 0), (.17, .17, .03))
with M.prop('Barrel', 'Props', cell='SafetyBlue') as s:
    s.rings([[(r_ * math.cos(k * math.pi / 4), r_ * math.sin(k * math.pi / 4), z) for k in range(8)]
             for r_, z in ((.24, 0), (.26, .29), (.24, .58))])
with M.prop('Crate', 'Props', cell='Plywood') as s:
    s.box((-.4, -.4, 0), (.4, .4, .6))
with M.prop('Extinguisher', 'Props', cell='SafetyRed') as s:
    s.cylinder((0, 0, 0), (0, 0, .36), .075, 8)
    with s.cell('BlackPlastic'):
        s.box((-.03, -.03, .36), (.03, .03, .44))
        s.beam((0, -.02, .44), (0, .1, .41), .03, .015, up=(0, 0, 1))

# Where they stand.
for i, (u, v) in enumerate([(-19.5, 19.4), (-21.0, 16.9), (-20.6, -12.9), (19.1, 13.6), (12.4, -21.6), (-29.9, -9.6),
                            (8.6, -23.6)]):
    M.place('ToolChest', site(u, v, F0), YAW + RNG.uniform(-25, 25) + 90 * (i % 4))
for sg in (-1, 1):
    for u in (16.0, 20.0, 24.0, 28.0, 32.0):
        M.place('Cone', site(u + RNG.uniform(-.3, .3), sg * 13.0, F0), RNG.uniform(0, 60))
for u, v in ((-5.3, 17.4), (-.7, 17.4), (-5.3, 21.3), (-.7, 21.3)):
    M.place('Cone', site(u, v, F0), RNG.uniform(0, 60))
for u, v in ((-30.2, 9.1), (-29.6, 9.4), (-30.0, 8.5), (-27.9, 12.7), (19.6, -21.1), (19.2, -21.6), (-17.6, 24.4)):
    M.place('Barrel', site(u, v, F0), RNG.uniform(0, 90))
for k, v in enumerate((-6.0, -2.0, 2.0, 6.0)):
    for z in (1.53, 3.03, 4.43):
        if (k + int(z)) % 3 == 0:
            continue
        for dv in (-.9, .9):
            M.place('Crate', site(-31.5, v + dv, F0 + z), YAW + RNG.uniform(-6, 6), scale=RNG.uniform(.85, 1.15), collider=False)
for u, v in ((-30.4, -11.0), (-29.5, -11.3), (-30.0, -10.6), (19.6, 12.9), (20.5, 13.1), (19.7, -12.9), (-27.6, -19.3),
             (-26.7, -19.6), (14.6, 30.0)):
    M.place('Crate', site(u, v, F0), YAW + RNG.uniform(-20, 20))
M.place('Crate', site(-30.0, -10.8, F0 + .6), YAW + 10, collider=False)
for u, sv in ((-16.5, 1), (-16.5, -1), (13.5, 1), (13.5, -1), (-9.5, 1)):
    M.place('Extinguisher', site(u + .45, sv * (GO - .05), F0), YAW + 90 * sv)
for p in ((du + .4, dv - 1.6, F0), (OF[0] + .3, OF[2] + .3, F0), (-6.0, 16.6, D), (6.0, -16.6, D), (MAST_U - 1.0, 21.2, 44.0),
          (MAST_U - 1.0, -21.2, 64.0)):
    M.place('Extinguisher', site(*p), YAW + RNG.uniform(0, 90))

# =====================================================================================================================
# Floor paint and traces of use (VabDecals, blended): hazard lines along the platform's path, chevrons and words
# between the rails, the walkway from Mission Control, parking boxes, keep-out under the hook, bay numbers, joints,
# tyre tracks, stains, drains, cable pits; level plates on the decks' fascias.
with piece(M, 'Decals', 'VabDecals', uv=True, interior=True, shadow=False) as t:
    Z = F0
    for sg in (-1, 1):
        decal(t, 'HazardLine', (24.0, sg * 12.6, Z), (1, 0, 0), 20.0, .3)
        decal(t, 'HazardLine', (.85, sg * 11.6, Z), (1, 0, 0), 26.3, .25)
    decal(t, 'HazardLine', (-12.6, 0, Z), (0, 1, 0), 23.0, .25)
    decal(t, 'Chevrons', (21.0, 0, Z), (1, 0, 0), 12.0, 3.0)
    decal(t, 'KeepClear', (29.0, 0, Z), (0, 1, 0), 9.0, 1.6, lift=.014)
    decal(t, 'HighBay', (32.4, 0, Z), (0, 1, 0), 8.0, 1.5, lift=.014)
    # walkway from Mission Control's door to the station and the south stair, arrows on it
    walk = [(-9.4, -25.0), (-5.2, -27.3), (-.4, -31.0), (2.3, -31.5)]
    for a, b in zip(walk, walk[1:]):
        c = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, Z)
        decal(t, 'Walkway', c, (b[0] - a[0], b[1] - a[1], 0), math.dist(a, b) + .8, 1.6, lift=.01)
        decal(t, 'Arrow', (c[0], c[1], Z), (b[0] - a[0], b[1] - a[1], 0), 1.0, 1.0, lift=.016)
    # parking boxes of the forklift and the tug
    for (cu, cv, lu, lv) in ((30.05, -14.1, 4.4, 1.9), (-27.6, 11.6, 3.9, 2.1)):
        for sv in (-1, 1):
            decal(t, 'YellowLine', (cu, cv + sv * lv / 2, Z), (1, 0, 0), lu, .1)
            decal(t, 'YellowLine', (cu + sv * lu / 2, cv, Z), (0, 1, 0), lv + .1, .1)
    decal(t, 'KeepOut', (CRANES[0][0], CRANES[0][1] + .3, Z), (1, 0, 0), 4.2, 4.2)
    for name, (u, v) in (('Bay1', (-4.0, 27.5)), ('Bay2', (-29.5, 0.0)), ('Bay3', (-16.5, -21.5)), ('Bay4', (13.6, -29.0))):
        decal(t, name, (u, v, Z), (-1, 0, 0) if u > 0 else (1, 0, 0), 2.4, 2.4)
    # expansion joints
    for u, half in ((-24.0, 22.0), (24.0, 24.0)):
        decal(t, 'Joint', (u, 0, Z), (0, 1, 0), 2 * half, .07, lift=.008)
    for sg in (-1, 1):
        decal(t, 'Joint', (0, sg * 24.0, Z), (1, 0, 0), 46.0 if sg > 0 else 30.0, .07, lift=.008)
    # tyre tracks of the forklift and the tug
    for a, b in (((33.0, -13.5), (15.0, -13.6)), ((15.0, -13.6), (3.0, -19.8)), ((33.0, 13.5), (15.0, 13.4)),
                 ((-9.5, -19.6), (-25.5, -20.4)), ((-26.0, 11.8), (-12.0, 18.2)), ((-28.5, 9.0), (-29.8, -9.0))):
        decal(t, 'Tyres', ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, Z), (b[0] - a[0], b[1] - a[1], 0), math.dist(a, b), 1.3,
              lift=.006)
    # stains, oil under the machines, scuffs
    for u, v, size in ((30.0, -14.1, 2.2), (-27.6, 11.6, 2.0), (-24.0, 14.0, 2.4), (-14.0, 22.8, 3.0)):
        decal(t, 'Oil', (u + RNG.uniform(-.5, .5), v + RNG.uniform(-.3, .3), Z), (math.cos(RNG.uniform(0, 3)), math.sin(RNG.uniform(0, 3)), 0),
              size, size * .8, lift=.007)
    k = 0
    while k < 30:
        r_, a = math.sqrt(RNG.random()) * 33.0, RNG.uniform(0, math.tau)
        u, v = r_ * math.cos(a), r_ * math.sin(a)
        if AD.outside(site(u, v, Z)) < 2.0:
            continue
        name = RNG.choice(['Stain0', 'Stain0', 'Stain1', 'Scuffs', 'Scuffs', 'Oil'])
        size = RNG.uniform(1.5, 4.5)
        ang = RNG.uniform(0, math.pi)
        decal(t, name, (u, v, Z), (math.cos(ang), math.sin(ang), 0), size, size * RNG.uniform(.6, 1.0), lift=.004 + .001 * (k % 4))
        k += 1
    # filled cracks, worn walking lines, grime round the columns' feet, scuffs at the door from Mission Control
    k = 0
    while k < 9:
        r_, a = math.sqrt(RNG.random()) * 32.0, RNG.uniform(0, math.tau)
        u, v = r_ * math.cos(a), r_ * math.sin(a)
        if AD.outside(site(u, v, Z)) < 3.0 or (abs(v) < 12.0 and u > -13.0):
            continue
        ang = RNG.uniform(0, math.pi)
        decal(t, 'Crack', (u, v, Z), (math.cos(ang), math.sin(ang), 0), RNG.uniform(3.0, 8.0), RNG.uniform(.25, .4), lift=.005)
        k += 1
    for a, b in zip(walk, walk[1:]):
        decal(t, 'Walkwear', ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, Z), (b[0] - a[0], b[1] - a[1], 0), math.dist(a, b) + .6, 1.1,
              lift=.018)
    for a, b in (((5.6, 31.0), (12.6, 25.6)), ((5.6, -31.0), (12.6, -25.6)), ((-9.0, -24.6), (-14.0, -20.0))):
        decal(t, 'Walkwear', ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, Z), (b[0] - a[0], b[1] - a[1], 0), math.dist(a, b), 1.2,
              lift=.011)
    for u, v in gallery_cols:
        ang = RNG.uniform(0, math.pi)
        size = RNG.uniform(1.1, 1.7)
        decal(t, 'ColumnGrime', (u, v, Z), (math.cos(ang), math.sin(ang), 0), size, size * RNG.uniform(.8, 1.0), lift=.0065)
    decal(t, 'Scuffs', (-9.9, -25.2, Z), (1, .4, 0), 2.6, 2.0, lift=.0125)
    for u, v in ((30.0, 13.9), (30.0, -13.9), (-20.0, 10.4), (-20.0, -10.4), (-2.0, -24.5), (2.0, 25.0)):
        decal(t, 'Drain', (u, v, Z), (1, 0, 0), .7, .7, lift=.009)
    for u, v in ((8.2, -25.7), (13.0, -19.6), (13.0, 19.6), (-9.5, 18.3), (-9.5, -18.3), (-29.9, -10.0), (-14.5, 13.0)):
        decal(t, 'PitCover', (u, v, Z), (1, 0, 0), 1.2, .9, lift=.009)
    decal(t, 'Mat', (du + .9, dv, Z), (0, 1, 0), 2.4, 1.6, lift=.01)
    # level plates on the decks' inner fascias, readable from the floor and the gallery
    for z in DECKS:
        for sg in (-1, 1):
            for u in (-5.0, 5.0):
                vv = sg * inner_v(u)
                d = (u / math.hypot(u, vv), vv / math.hypot(u, vv))
                rr = math.hypot(u, vv) - .07 - .02
                decal(t, f'Deck{int(z)}', (d[0] * rr, d[1] * rr, z - .45), (d[1], -d[0], 0), 2.8, .7, normal=(-d[0], -d[1], 0),
                      lift=0.0)

# =====================================================================================================================
# Fire water and air: a red riser up the mast on each side, a header under each deck's outer edge with hose valves, a
# grey compressed-air line beside it; steel pipes in 10 m lengths with flanges.
PIPES = [(sg, col, du_, r_, MAST_U - MAST_H - .5 + du_, sg * (MAST_V - MAST_H - .4))
         for sg in (-1, 1) for col, du_, r_ in (('RedPaint', 0.0, .1), ('GreyPaint', .45, .05))]
with piece(M, 'Risers', 'VabMachines', default='RedPaint', interior=True) as t:
    for sg, col, du_, r_, pu, pv in PIPES:
        with t.surface(col):
            z = F0
            while z < DECKS[-1] - 1.0:
                z1 = min(z + 10.0, DECKS[-1] - .9)
                t.cylinder((pu, pv, z), (pu, pv, z1), r_, 8)
                t.cylinder((pu, pv, z1 - .06), (pu, pv, z1 + .06), r_ + .05, 8)
                z = z1
for z in DECKS:
    with piece(M, f'Pipes{int(z)}', 'VabMachines', default='RedPaint', interior=True) as t:
        for sg, col, du_, r_, pu, pv in PIPES:
            inner, outer = DECK_INFO[(z, sg)]
            zz = z - .9 - (.25 if du_ else 0)
            pts = [(u, v - sg * (.5 + du_), zz) for u, v in outer] + [(pu, pv, zz)]
            with t.surface(col):
                t.tube_path(pts[:9], r_, 6)                          # in two runs, each under 40 m across
                t.tube_path(pts[8:], r_, 6)
                if not du_:
                    for k in (3, 9, 14):                                 # hose valves up through the deck
                        u, v = outer[k]
                        v -= sg * .5
                        t.cylinder((u, v, zz), (u, v, z + .7), .05, 8)
                        with t.surface('Brass'):
                            t.cylinder((u - .12, v, z + .7), (u + .12, v, z + .7), .06, 8)

# =====================================================================================================================
# Lights: four high-bay spots under the ring girder, work lamps on the decks, the gallery's lamp posts, two tripod
# lamps on the shop floor, the station's desk lamp, the office and the tent.
WARM, NEUTRAL = (1.0, .88, .72), (1.0, .95, .88)
for k in range(4):
    a = k * math.pi / 2 + math.pi / 4
    r_ = RING_R - .3
    p = site(r_ * math.cos(a), r_ * math.sin(a), RING_Z - 2.4)
    du_, dv_ = V.vec(-.55 * r_ * math.cos(a), -.55 * r_ * math.sin(a))
    M.light('spot', p, dir=(du_, dv_, -(RING_Z - 2.4 - F0)), range=140, outer=62, inner=40, color=WARM, intensity=40000)
for z in (DECKS[0], DECKS[2]):
    for sg in (-1, 1):
        M.light('spot', site(-2.0, sg * (R_IN - .8), z - 1.9), dir=(0, 0, -1), outer=150, inner=80, range=24, intensity=900, color=NEUTRAL)
for sg in (-1, 1):
    M.light('spot', site(0.0, sg * (GO - 2.8), D + 2.9), dir=(0, 0, -1), outer=150, inner=90, range=16, intensity=550, color=WARM)
for u, v in ((-11.3, 18.0), (-18.6, -11.4)):
    M.light('spot', site(u, v, F0 + 2.9), dir=(0, 0, -1), outer=150, inner=90, range=16, intensity=550, color=NEUTRAL)
M.light('point', site(du - .2, dv + 1.15, DESK_Z + .45), range=5, intensity=40, color=WARM)
M.light('point', site(23.5, 17.3, F0 + 2.4), range=7, intensity=120, color=NEUTRAL)
M.light('point', site(23.0, -16.5, F0 + 4.1), range=6, intensity=150, color=NEUTRAL)


# Night: the egg as a lantern. A ring of floor floods a little inside the wall, between the ribs and clear of the door,
# the masts and the admin portal, wash the white cell steel from its foot (bright there, fading toward the crown); a
# weaker ring clamped to the frame at half height carries the light on up to the crown in a cooler white; four high
# fills give the shop floor and the gallery a low even level. All 'night': by day nothing of this is looked at.
WALL_R, WALL_A = B.floor_r - 1.6, (34, 47, 72, 88, 104, 120, 136, 152, 168, 184, 200, 216, 232, 265, 281, 316, 329)
COOL = (.84, .91, 1.0)


def vab_unit(a):
    return V.vec(math.cos(a), math.sin(a))


with M.piece('VabWallFloods', 'Props', interior=True, cell='PaintedGreyMetal') as s:
    for deg in WALL_A:
        a = math.radians(deg)
        rr = vab_unit(a)
        tt = V.vec(-math.sin(a), math.cos(a))
        p = site(WALL_R * math.cos(a), WALL_R * math.sin(a), F0)
        w = site(B.r_at(46.0) * math.cos(a), B.r_at(46.0) * math.sin(a), 46.0)   # aimed high: the frame keeps its shading at the foot
        n = lay.norm(lay.sub(w, (p[0], p[1], F0 + .35)))
        side = lay.norm(lay.cross(n, (tt[0], tt[1], 0.0)))
        s.obox((p[0], p[1], F0 + .04), (tt[0] * .32, tt[1] * .32, 0), (rr[0] * .26, rr[1] * .26, 0), (0, 0, .04))
        for k in (-1, 1):                                                     # the yoke's two cheeks
            s.obox((p[0] + tt[0] * .3 * k, p[1] + tt[1] * .3 * k, F0 + .2), (tt[0] * .02, tt[1] * .02, 0), (rr[0] * .06, rr[1] * .06, 0), (0, 0, .14))
        c = (p[0] + n[0] * .1, p[1] + n[1] * .1, F0 + .34 + n[2] * .1)
        s.obox(c, (tt[0] * .27, tt[1] * .27, 0), lay.mul(side, .2), lay.mul(n, .13))
        with s.cell('LampGlow'):
            s.obox(lay.add(c, lay.mul(n, .135)), (tt[0] * .23, tt[1] * .23, 0), lay.mul(side, .16), lay.mul(n, .006))
        src = (c[0] - rr[0] * 3.0, c[1] - rr[1] * 3.0, c[2] + 1.2)          # light from 3 m inside, so the wall foot is not at point blank
        M.light('spot', src, dir=lay.norm(lay.sub(w, src)), range=100, outer=56, inner=26, color=WARM, intensity=6500, when='night')
        cbox(WALL_R * math.cos(a), WALL_R * math.sin(a), F0, .7, .7, .5, yaw=deg)
UPPER_Z = 62.0
with M.piece('VabFrameLamps', 'Props', interior=True, cell='PaintedWhiteMetal') as s:
    for k in range(8):
        a = math.tau * (k + .5) / 8
        r_ = B.r_at(UPPER_Z) - 1.1
        rr = vab_unit(a)
        tt = V.vec(-math.sin(a), math.cos(a))
        p = site(r_ * math.cos(a), r_ * math.sin(a), UPPER_Z)
        top = site((B.r_at(118.0) - 2.0) * math.cos(a), (B.r_at(118.0) - 2.0) * math.sin(a), 118.0)
        n = lay.norm(lay.sub(top, p))
        side = lay.norm(lay.cross(n, (tt[0], tt[1], 0.0)))
        s.obox(lay.add(p, (rr[0] * .45, rr[1] * .45, -.15)), (rr[0] * .45, rr[1] * .45, 0), (tt[0] * .06, tt[1] * .06, 0), (0, 0, .06))
        s.obox(p, (tt[0] * .22, tt[1] * .22, 0), lay.mul(side, .16), lay.mul(n, .12))
        with s.cell('LampGlow'):
            s.obox(lay.add(p, lay.mul(n, .125)), (tt[0] * .18, tt[1] * .18, 0), lay.mul(side, .12), lay.mul(n, .006))
        M.light('spot', lay.add(lay.add(p, lay.mul(n, .2)), (-rr[0] * 1.5, -rr[1] * 1.5, 0)), dir=n, range=82, outer=46, inner=16, color=COOL,
                intensity=5200, when='night')
for k in range(4):
    a = k * math.pi / 2
    M.light('point', site(21.0 * math.cos(a), 21.0 * math.sin(a), F0 + 18.0), range=34, intensity=900, color=WARM, when='night')

# Visit places.
M.visit('vab-floor', 'VAB floor', site(-6, -24, F0), YAW + 55)
M.visit('vab-gallery', 'VAB gallery', site(-8, -14, D), YAW + 90)
M.visit('vab-deck', 'VAB work deck', site(-2.0, 21.0, DECKS[1]), YAW - 80)
